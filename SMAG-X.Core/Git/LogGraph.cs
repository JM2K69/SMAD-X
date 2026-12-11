using System.Text;

namespace SMAGX.Git;

/// <summary>
/// Le graphe de « git log --graph », porté de graph.c (Git 2.56.1) : une colonne par branche en cours, des lignes de
/// fusion (« |\ ») et de rapprochement (« |/ », « _ ») entre les commits, une couleur par colonne. SMAG-X se comporte
/// comme un terminal : les traits sont toujours colorés, comme avec color.ui=auto dans un vrai terminal.
/// </summary>
internal sealed class LogGraph
{
    private enum State { Padding, Skip, PreCommit, Commit, PostMerge, Collapsing }

    private struct Column
    {
        public ObjectId Commit;
        public int Color;
    }

    /// <summary>Les couleurs des colonnes (column_colors_ansi), la dernière remettant la couleur par défaut.</summary>
    private static readonly string[] Colors =
    [
        "\u001b[31m", "\u001b[32m", "\u001b[33m", "\u001b[34m", "\u001b[35m", "\u001b[36m",
        "\u001b[1;31m", "\u001b[1;32m", "\u001b[1;33m", "\u001b[1;34m", "\u001b[1;35m", "\u001b[1;36m",
        Ansi.Reset
    ];

    private static readonly int ColorsMax = Colors.Length - 1;
    private static readonly char[] MergeChars = ['/', '|', '\\'];

    private readonly Repository _repo;
    private readonly Func<ObjectId, bool> _interesting;
    private ObjectId? _commit;
    private List<ObjectId> _parents = [];
    private int _numParents, _width, _expansionRow;
    private State _state = State.Padding, _prevState = State.Padding;
    private int _commitIndex, _prevCommitIndex, _mergeLayout, _edgesAdded, _prevEdgesAdded;
    private int _capacity = 30, _numColumns, _numNewColumns, _mappingSize;
    private Column[] _columns, _newColumns;
    private int[] _mapping, _oldMapping;
    private int _defaultColor;

    /// <param name="interesting">Les commits que le log affiche : les autres parents ne sont pas dessinés.</param>
    public LogGraph(Repository repo, Func<ObjectId, bool> interesting)
    {
        _repo = repo;
        _interesting = interesting;
        _columns = new Column[_capacity];
        _newColumns = new Column[_capacity];
        _mapping = NewMapping(2 * _capacity);
        _oldMapping = NewMapping(2 * _capacity);
        _defaultColor = ColorsMax - 1; // le premier incrément donne la première couleur
    }

    private static int[] NewMapping(int size) => Enumerable.Repeat(-1, size).ToArray();

    /// <summary>
    /// L'ordre de « git log --graph » (--topo-order) : un commit ne sort qu'après tous ses enfants affichés, et les
    /// derniers parents rendus disponibles sortent les premiers (une pile), si bien qu'une branche fusionnée suit sa fusion.
    /// </summary>
    public static List<ObjectId> TopoOrder(Repository repo, IReadOnlyList<ObjectId> walked)
    {
        var listed = walked.ToHashSet();
        var indegree = walked.ToDictionary(id => id, _ => 1);
        foreach (var id in walked)
            foreach (var parent in repo.GetCommit(id).Parents)
                if (indegree.TryGetValue(parent, out var n)) indegree[parent] = n + 1;
        var stack = walked.Where(id => indegree[id] == 1).Reverse().ToList();
        var result = new List<ObjectId>();
        while (stack.Count > 0)
        {
            var id = stack[^1];
            stack.RemoveAt(stack.Count - 1);
            foreach (var parent in repo.GetCommit(id).Parents)
            {
                if (!listed.Contains(parent) || indegree[parent] == 0) continue;
                if (--indegree[parent] == 1) stack.Add(parent);
            }
            indegree[id] = 0;
            result.Add(id);
        }
        return result;
    }

    // ── La ligne en cours d'écriture : son texte (couleurs comprises) et sa largeur à l'écran ──

    private sealed class Line
    {
        public readonly StringBuilder Text = new();
        public int Width;
        public void Add(char c) { Text.Append(c); Width++; }
        public void Add(char c, int count) { Text.Append(c, count); Width += count; }
        public void Add(string s) { Text.Append(s); Width += s.Length; }
    }

    private static void WriteColumn(Line line, Column column, char c)
    {
        var colored = column.Color < ColorsMax;
        if (colored) line.Text.Append(Colors[column.Color]);
        line.Add(c);
        if (colored) line.Text.Append(Colors[ColorsMax]);
    }

    private void PadHorizontally(Line line)
    {
        if (line.Width < _width) line.Add(' ', _width - line.Width);
    }

    // ── L'état des colonnes, d'un commit au suivant ──

    /// <summary>Prépare le dessin d'un nouveau commit (graph_update).</summary>
    public void Update(ObjectId commit)
    {
        _commit = commit;
        _parents = _repo.GetCommit(commit).Parents.Where(_interesting).ToList();
        _numParents = _parents.Count;
        _prevCommitIndex = _commitIndex;
        UpdateColumns();
        _expansionRow = 0;
        if (_state != State.Padding) _state = State.Skip;
        else if (NeedsPreCommitLine) _state = State.PreCommit;
        else _state = State.Commit;
    }

    private void UpdateState(State state)
    {
        _prevState = _state;
        _state = state;
    }

    private void EnsureCapacity(int columns)
    {
        if (_capacity >= columns) return;
        do _capacity *= 2; while (_capacity < columns);
        Array.Resize(ref _columns, _capacity);
        Array.Resize(ref _newColumns, _capacity);
        Grow(ref _mapping, 2 * _capacity);
        Grow(ref _oldMapping, 2 * _capacity);
    }

    private static void Grow(ref int[] mapping, int size)
    {
        var old = mapping.Length;
        Array.Resize(ref mapping, size);
        Array.Fill(mapping, -1, old, size - old);
    }

    private int CurrentColumnColor => _defaultColor;

    private void IncrementColumnColor() => _defaultColor = (_defaultColor + 1) % ColorsMax;

    private int FindCommitColor(ObjectId commit)
    {
        for (var i = 0; i < _numColumns; i++)
            if (_columns[i].Commit.Equals(commit)) return _columns[i].Color;
        return CurrentColumnColor;
    }

    private int FindNewColumn(ObjectId commit)
    {
        for (var i = 0; i < _numNewColumns; i++)
            if (_newColumns[i].Commit.Equals(commit)) return i;
        return -1;
    }

    private void InsertIntoNewColumns(ObjectId commit, int index)
    {
        var i = FindNewColumn(commit);
        int mappingIndex;
        if (i < 0)
        {
            i = _numNewColumns++;
            _newColumns[i] = new Column { Commit = commit, Color = FindCommitColor(commit) };
        }
        if (_numParents > 1 && index > -1 && _mergeLayout == -1)
        {
            // Le premier parent d'une fusion : la forme de la ligne de fusion dépend de la colonne de ce parent
            var dist = index - i;
            var shift = dist > 1 ? 2 * dist - 3 : 1;
            _mergeLayout = dist > 0 ? 0 : 1;
            _edgesAdded = _numParents + _mergeLayout - 2;
            mappingIndex = _width + (_mergeLayout - 1) * shift;
            _width += 2 * _mergeLayout;
        }
        else if (_edgesAdded > 0 && i == _mapping[_width - 2])
        {
            // Une colonne ajoutée par une fusion, mais ce parent est dans la dernière colonne : les deux traits se rejoignent
            mappingIndex = _width - 2;
            _edgesAdded = -1;
        }
        else
        {
            mappingIndex = _width;
            _width += 2;
        }
        _mapping[mappingIndex] = i;
    }

    private void UpdateColumns()
    {
        (_columns, _newColumns) = (_newColumns, _columns);
        _numColumns = _numNewColumns;
        _numNewColumns = 0;

        var maxNewColumns = _numColumns + _numParents;
        EnsureCapacity(maxNewColumns);
        _mappingSize = 2 * maxNewColumns;
        for (var i = 0; i < _mappingSize; i++) _mapping[i] = -1;
        _width = 0;
        _prevEdgesAdded = _edgesAdded;
        _edgesAdded = 0;

        var seenThis = false;
        var isCommitInColumns = true;
        for (var i = 0; i <= _numColumns; i++)
        {
            ObjectId columnCommit;
            if (i == _numColumns)
            {
                if (seenThis) break;
                isCommitInColumns = false;
                columnCommit = _commit!.Value;
            }
            else columnCommit = _columns[i].Commit;

            if (columnCommit.Equals(_commit!.Value))
            {
                seenThis = true;
                _commitIndex = i;
                _mergeLayout = -1;
                foreach (var parent in _parents)
                {
                    // Une fusion, ou une colonne neuve sans enfant : couleur suivante
                    if (_numParents > 1 || !isCommitInColumns) IncrementColumnColor();
                    InsertIntoNewColumns(parent, i);
                }
                // Le commit prend au moins deux caractères, même sans parent
                if (_numParents == 0) _width += 2;
            }
            else InsertIntoNewColumns(columnCommit, -1);
        }
        while (_mappingSize > 1 && _mapping[_mappingSize - 1] < 0) _mappingSize--;
    }

    private int NumDashedParents => _numParents + _mergeLayout - 3;

    private int NumExpansionRows => NumDashedParents * 2;

    private bool NeedsPreCommitLine => _numParents >= 3 && _commitIndex < _numColumns - 1 && _expansionRow < NumExpansionRows;

    private bool IsMappingCorrect()
    {
        // Chaque colonne est à sa place, ou une place à droite (le « / » de cette ligne l'y amène)
        for (var i = 0; i < _mappingSize; i++)
        {
            var target = _mapping[i];
            if (target >= 0 && target != i / 2) return false;
        }
        return true;
    }

    public bool IsCommitFinished => _state == State.Padding;

    // ── Les lignes ──

    private void OutputPaddingLine(Line line)
    {
        for (var i = 0; i < _numNewColumns; i++)
        {
            WriteColumn(line, _newColumns[i], '|');
            line.Add(' ');
        }
    }

    private void OutputSkipLine(Line line)
    {
        line.Add("...");
        UpdateState(NeedsPreCommitLine ? State.PreCommit : State.Commit);
    }

    private void OutputPreCommitLine(Line line)
    {
        // Une fusion de trois parents ou plus : deux lignes de plus par parent au-delà de deux, pour lui faire de la place
        var seenThis = false;
        for (var i = 0; i < _numColumns; i++)
        {
            var column = _columns[i];
            if (column.Commit.Equals(_commit!.Value))
            {
                seenThis = true;
                WriteColumn(line, column, '|');
                line.Add(' ', _expansionRow);
            }
            else if (seenThis && _expansionRow == 0)
                WriteColumn(line, column, _prevState == State.PostMerge && _prevCommitIndex < i ? '\\' : '|');
            else if (seenThis && _expansionRow > 0)
                WriteColumn(line, column, '\\');
            else
                WriteColumn(line, column, '|');
            line.Add(' ');
        }
        _expansionRow++;
        if (!NeedsPreCommitLine) UpdateState(State.Commit);
    }

    private void DrawOctopusMerge(Line line)
    {
        var dashedParents = NumDashedParents;
        for (var i = 0; i < dashedParents; i++)
        {
            var j = _mapping[(_commitIndex + i + 2) * 2];
            var column = _newColumns[j];
            WriteColumn(line, column, '-');
            WriteColumn(line, column, i == dashedParents - 1 ? '.' : '-');
        }
    }

    private void OutputCommitLine(Line line)
    {
        var seenThis = false;
        for (var i = 0; i <= _numColumns; i++)
        {
            ObjectId columnCommit;
            if (i == _numColumns)
            {
                if (seenThis) break;
                columnCommit = _commit!.Value;
            }
            else columnCommit = _columns[i].Commit;

            if (columnCommit.Equals(_commit!.Value))
            {
                seenThis = true;
                line.Add('*');
                if (_numParents > 2) DrawOctopusMerge(line);
            }
            else if (seenThis && _edgesAdded > 1)
                WriteColumn(line, _columns[i], '\\');
            else if (seenThis && _edgesAdded == 1)
                // Une fusion penchée à droite : un « \ » de la ligne précédente continue en « \ »
                WriteColumn(line, _columns[i], _prevState == State.PostMerge && _prevEdgesAdded > 0 && _prevCommitIndex < i ? '\\' : '|');
            else if (_prevState == State.Collapsing && _oldMapping[2 * i + 1] == i && _mapping[2 * i] < i)
                WriteColumn(line, _columns[i], '/');
            else
                WriteColumn(line, _columns[i], '|');
            line.Add(' ');
        }
        if (_numParents > 1) UpdateState(State.PostMerge);
        else if (IsMappingCorrect()) UpdateState(State.Padding);
        else UpdateState(State.Collapsing);
    }

    private void OutputPostMergeLine(Line line)
    {
        var seenThis = false;
        var firstParent = _parents[0];
        Column? parentColumn = null;
        for (var i = 0; i <= _numColumns; i++)
        {
            ObjectId columnCommit;
            if (i == _numColumns)
            {
                if (seenThis) break;
                columnCommit = _commit!.Value;
            }
            else columnCommit = _columns[i].Commit;

            if (columnCommit.Equals(_commit!.Value))
            {
                // La fusion : un trait vers la colonne de chaque parent
                seenThis = true;
                var index = _mergeLayout;
                for (var j = 0; j < _numParents; j++)
                {
                    var parentIndex = FindNewColumn(_parents[j]);
                    WriteColumn(line, _newColumns[parentIndex], MergeChars[index]);
                    if (index == 2)
                    {
                        if (_edgesAdded > 0 || j < _numParents - 1) line.Add(' ');
                    }
                    else index++;
                }
                if (_edgesAdded == 0) line.Add(' ');
            }
            else if (seenThis)
            {
                WriteColumn(line, _columns[i], _edgesAdded > 0 ? '\\' : '|');
                line.Add(' ');
            }
            else
            {
                WriteColumn(line, _columns[i], '|');
                if (_mergeLayout != 0 || i != _commitIndex - 1)
                {
                    if (parentColumn is { } p) WriteColumn(line, p, '_');
                    else line.Add(' ');
                }
            }
            if (i < _numColumns && columnCommit.Equals(firstParent)) parentColumn = _columns[i];
        }
        UpdateState(IsMappingCorrect() ? State.Padding : State.Collapsing);
    }

    private void OutputCollapsingLine(Line line)
    {
        var usedHorizontal = false;
        var horizontalEdge = -1;
        var horizontalEdgeTarget = -1;

        (_mapping, _oldMapping) = (_oldMapping, _mapping);
        for (var i = 0; i < _mappingSize; i++) _mapping[i] = -1;

        for (var i = 0; i < _mappingSize; i++)
        {
            var target = _oldMapping[i];
            if (target < 0) continue;
            // Une branche ne va jamais vers la droite : elle reste en place ou glisse d'un cran à gauche
            if (target * 2 == i)
                _mapping[i] = target;
            else if (_mapping[i - 1] < 0)
            {
                _mapping[i - 1] = target;
                if (horizontalEdge == -1)
                {
                    horizontalEdge = i;
                    horizontalEdgeTarget = target;
                    for (var j = target * 2 + 3; j < i - 2; j += 2) _mapping[j] = target;
                }
            }
            else if (_mapping[i - 1] == target)
            {
                // Déjà rejointe par la branche de gauche, qui a le même parent
            }
            else
            {
                // Une autre branche à gauche : on la croise
                _mapping[i - 2] = target;
                if (horizontalEdge == -1)
                {
                    horizontalEdgeTarget = target;
                    horizontalEdge = i - 1;
                    for (var j = target * 2 + 3; j < i - 2; j += 2) _mapping[j] = target;
                }
            }
        }

        Array.Copy(_mapping, _oldMapping, _mappingSize);
        if (_mapping[_mappingSize - 1] < 0) _mappingSize--;

        for (var i = 0; i < _mappingSize; i++)
        {
            var target = _mapping[i];
            if (target < 0)
                line.Add(' ');
            else if (target * 2 == i)
                WriteColumn(line, _newColumns[target], '|');
            else if (target == horizontalEdgeTarget && i != horizontalEdge - 1)
            {
                // Tous les segments du trait horizontal, sauf le premier, s'arrêtent sur cette ligne
                if (i != target * 2 + 3) _mapping[i] = -1;
                usedHorizontal = true;
                WriteColumn(line, _newColumns[target], '_');
            }
            else
            {
                if (usedHorizontal && i < horizontalEdge) _mapping[i] = -1;
                WriteColumn(line, _newColumns[target], '/');
            }
        }
        if (IsMappingCorrect()) UpdateState(State.Padding);
    }

    /// <summary>La ligne suivante du graphe (graph_next_line), et si c'est celle du commit.</summary>
    private (string Text, bool CommitLine) NextLine()
    {
        var line = new Line();
        var commitLine = false;
        switch (_state)
        {
            case State.Padding: OutputPaddingLine(line); break;
            case State.Skip: OutputSkipLine(line); break;
            case State.PreCommit: OutputPreCommitLine(line); break;
            case State.Commit: OutputCommitLine(line); commitLine = true; break;
            case State.PostMerge: OutputPostMergeLine(line); break;
            case State.Collapsing: OutputCollapsingLine(line); break;
        }
        PadHorizontally(line);
        return (line.Text.ToString(), commitLine);
    }

    /// <summary>Le préfixe d'une ligne qui ne change pas le graphe (graph_padding_line) : la séparation entre deux commits, les lignes d'un diff.</summary>
    public string PaddingLine()
    {
        if (_state != State.Commit) return NextLine().Text;
        var line = new Line();
        for (var i = 0; i < _numColumns; i++)
        {
            var column = _columns[i];
            WriteColumn(line, column, '|');
            if (column.Commit.Equals(_commit!.Value) && _numParents > 2) line.Add(' ', (_numParents - 2) * 2);
            else line.Add(' ');
        }
        PadHorizontally(line);
        _prevState = State.Padding;
        return line.Text.ToString();
    }

    /// <summary>Les lignes du graphe jusqu'à celle du commit, qui reste ouverte pour l'en-tête (graph_show_commit).</summary>
    public void ShowCommit(StringBuilder text)
    {
        if (IsCommitFinished)
        {
            text.Append(PaddingLine());
            return;
        }
        var shown = false;
        while (!shown && !IsCommitFinished)
        {
            (var line, shown) = NextLine();
            text.Append(line);
            if (!shown) text.Append('\n');
        }
    }

    /// <summary>La ligne suivante du graphe, sans fin de ligne (graph_show_oneline).</summary>
    public void ShowOneline(StringBuilder text) => text.Append(NextLine().Text);

    /// <summary>Le message du commit, chaque ligne après la première précédée du graphe, puis le reste du graphe (graph_show_commit_msg).</summary>
    public void ShowCommitMessage(StringBuilder text, string message)
    {
        var start = 0;
        while (start < message.Length)
        {
            var end = message.IndexOf('\n', start);
            var next = end < 0 ? message.Length : end + 1;
            text.Append(message, start, next - start);
            if (end >= 0 && next < message.Length) ShowOneline(text);
            start = next;
        }
        var newlineTerminated = message.Length > 0 && message[^1] == '\n';
        if (IsCommitFinished) return;
        if (!newlineTerminated) text.Append('\n');
        ShowRemainder(text);
        if (newlineTerminated) text.Append('\n');
    }

    private void ShowRemainder(StringBuilder text)
    {
        if (IsCommitFinished) return;
        while (true)
        {
            text.Append(NextLine().Text);
            if (IsCommitFinished) break;
            text.Append('\n');
        }
    }
}
