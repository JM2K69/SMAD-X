using SMADX.Models;
using SMAGX.Labs;

/// <summary>
/// Les scénarios propres à la documentation : un carnet de recettes, qu'aucun scénario fourni n'utilise. Les captures de
/// SMAG-X et de Studio ne montrent ainsi jamais un exercice fourni, ni sa solution (docs/README.md, « Règle : pas de
/// solution »). Partagé avec tools/StudioDocGenerator.
/// </summary>
public static class SmagxDocDemo
{
    private static LocalizedText L(string fr, string en) => LocalizedText.Of(fr, en);

    private static SmagxObjective O(string id, int points, LocalizedText title, LocalizedText hint, SmagxCheck check, bool guard = false) =>
        new() { Id = id, Points = guard ? 0 : points, Title = title, Hint = hint, Check = check, Guard = guard };

    /// <summary>Seul : une page de desserts à valider, un fichier de notes à garder hors du dépôt.</summary>
    public static SmagxLab Solo() => new()
    {
        Id = "carnet",
        Level = LabLevel.Beginner,
        DurationMinutes = 20,
        Title = L("Le carnet de recettes", "The recipe book"),
        Statement = L(
            """
            # Le carnet de recettes

            Le carnet de la classe a déjà un sommaire, dans un dépôt de votre poste. Il lui manque une page de desserts, et un fichier de notes traîne à côté.

            ## Votre mission

            1. Ajoutez une page `desserts.html` au carnet, dans un commit.
            2. Gardez `notes.txt` hors du dépôt : Git doit l'ignorer.
            """,
            """
            # The recipe book

            The class's recipe book already has a contents page, in a repository on your workstation. It lacks a desserts page, and a notes file lies around.

            ## Your mission

            1. Add a `desserts.html` page to the book, in a commit.
            2. Keep `notes.txt` out of the repository: Git must ignore it.
            """),
        Roles = [new SmagxRole { Id = "moi", Brief = L("Vous travaillez seul, sous votre propre identité.", "You work alone, under your own identity.") }],
        Setup = """
            $ git config --global user.name "{name}"
            $ git config --global user.email "{email}"
            $ git config --global init.defaultBranch main
            $ git init
            write index.html <h1>Carnet de recettes</h1>\n
            $ git add index.html
            $ git commit -m "Sommaire du carnet"
            write notes.txt idées de recettes\n
            """,
        Objectives =
        [
            O("desserts", 2, L("desserts.html est dans un commit de main", "desserts.html is in a commit of main"),
                L("Un fichier se prépare avant d'être validé.", "A file is staged before it is committed."),
                new SmagxCheck { Type = SmagxCheckType.FileInCommit, Role = "moi", Branch = "main", File = "desserts.html" }),
            O("notes", 1, L("Git ignore notes.txt", "Git ignores notes.txt"),
                L("Un fichier du dépôt liste ce que Git ne doit pas suivre.", "A file in the repository lists what Git must not track."),
                new SmagxCheck { Type = SmagxCheckType.Ignored, Role = "moi", File = "notes.txt" }),
            O("sommaire", 0, L("index.html reste dans le dernier commit", "index.html stays in the last commit"),
                L("", ""),
                new SmagxCheck { Type = SmagxCheckType.FileInCommit, Role = "moi", File = "index.html" }, guard: true)
        ]
    };

    private static LabQuestion Q(string id, string topicFr, string topicEn, LocalizedText title, LocalizedText why, int right, params (string Fr, string En)[] choices) => new()
    {
        Id = id, Title = title, Explanation = why, Topic = L(topicFr, topicEn),
        Choices = choices.Select((c, i) => new LabChoice { Id = ((char)('a' + i)).ToString(), Text = L(c.Fr, c.En), Correct = i == right }).ToList()
    };

    /// <summary>
    /// Sur la forge GitHub : le carnet, deux issues, une étiquette, un jalon et la pull request d'une collègue ; et des
    /// questions par domaine, vérifiées une seule fois. Rien ici ne vient du parcours de certification.
    /// </summary>
    public static SmagxLab Forge() => new()
    {
        Id = "carnet-forge",
        Level = LabLevel.Beginner,
        DurationMinutes = 15,
        QuestionChecks = 1,
        Title = L("Le carnet sur la forge", "The book on the forge"),
        Statement = L("# Le carnet sur la forge\n\nLe carnet de la classe est sur GitHub. Regardez son projet, puis répondez aux questions.",
            "# The book on the forge\n\nThe class's recipe book is on GitHub. Look at its project, then answer the questions."),
        Roles = [new SmagxRole { Id = "moi", Brief = L("Vous travaillez seul, sous votre propre identité.", "You work alone, under your own identity.") }],
        Setup = """
            forge github.example:classe/carnet
            @formateur
            $ git config --global user.name "Claire Petit"
            $ git config --global user.email claire.petit@lycee.example
            $ git config --global init.defaultBranch main
            mkdir carnet
            $ cd carnet
            $ git init
            write index.html <h1>Carnet de recettes</h1>\n
            write soupes.html <h2>Soupes</h2>\n<p>Velouté de potiron</p>\n
            $ git add .
            $ git commit -m "Sommaire du carnet"
            $ git remote add origin git@github.example:classe/carnet.git
            $ git push -u origin main
            label github.example:classe/carnet recette
            label github.example:classe/carnet question
            milestone github.example:classe/carnet repas de fin d'année
            protect github.example:classe/carnet main 1
            @camille
            $ git config --global user.name "Camille Roy"
            $ git config --global user.email camille.roy@lycee.example
            $ git clone git@github.example:classe/carnet.git
            $ cd carnet
            $ git switch -c soupe-oignon
            append soupes.html <p>Soupe à l'oignon</p>\n
            $ git commit -am "Soupe à l'oignon"
            $ git push -u origin soupe-oignon
            issue github.example:classe/carnet Combien de personnes par recette ?\nCertaines recettes sont pour quatre, d'autres pour six.
            issue github.example:classe/carnet Ajouter une soupe d'hiver\nIl n'y a qu'un velouté pour le moment.
            pull github.example:classe/carnet soupe-oignon main Soupe à l'oignon\nCloses #2. La recette de ma grand-mère, pour six personnes.
            @moi
            $ git config --global user.name "{name}"
            $ git config --global user.email "{email}"
            """,
        Questions =
        [
            Q("q1", "Le poste", "The workstation", L("Quelle commande liste les commits, du plus récent au plus ancien ?", "Which command lists the commits, newest first?"),
                L("git log parcourt l'historique depuis HEAD ; --oneline donne une ligne par commit.", "git log walks the history from HEAD; --oneline gives one line per commit."), 1,
                ("git add", "git add"), ("git log", "git log"), ("git switch", "git switch")),
            Q("q2", "La forge", "The forge", L("Dans le projet du carnet, quelle branche est protégée ?", "In the book's project, which branch is protected?"),
                L("L'onglet Réglages du projet le montre : main demande une approbation.", "The project's Settings tab shows it: main requires an approval."), 0,
                ("main", "main"), ("soupe-oignon", "soupe-oignon"), ("Aucune", "None")),
            Q("q3", "La forge", "The forge", L("Combien d'issues sont ouvertes dans le carnet ?", "How many issues are open in the book?"),
                L("L'onglet Issues indique leur nombre entre parenthèses.", "The Issues tab gives their number in brackets."), 2,
                ("Aucune", "None"), ("Une", "One"), ("Deux", "Two"))
        ]
    };

    /// <summary>À deux : le carnet publié sur la forge par le formateur, une page chacun.</summary>
    public static SmagxLab Pair() => new()
    {
        Id = "carnet-a-deux",
        Level = LabLevel.Intermediate,
        DurationMinutes = 30,
        Title = L("Le carnet à deux", "The book by two"),
        Statement = L(
            """
            # Le carnet à deux

            Le formateur a publié le carnet de recettes sur la forge : `classe/carnet`. Alice et Bob ont chacun leur poste et leur clé SSH, déjà ajoutée à leur compte.

            ## La mission

            - **Alice** ajoute une page `desserts.html`, **Bob** une page `entrees.html`.
            - Les deux pages arrivent sur la forge, et les deux postes finissent à jour.
            """,
            """
            # The book by two

            The trainer published the recipe book on the forge: `classe/carnet`. Alice and Bob each have their workstation and their SSH key, already added to their account.

            ## The mission

            - **Alice** adds a `desserts.html` page, **Bob** an `entrees.html` page.
            - Both pages reach the forge, and both workstations end up to date.
            """),
        Roles =
        [
            new SmagxRole { Id = "alice", Name = "Alice Martin", Email = "alice@lycee.example", Login = "alice", Serves = true,
                Brief = L("Ajoutez desserts.html au carnet, sur la forge.", "Add desserts.html to the book, on the forge.") },
            new SmagxRole { Id = "bob", Name = "Bob Durand", Email = "bob@lycee.example", Login = "bob",
                Brief = L("Ajoutez entrees.html au carnet, sur la forge.", "Add entrees.html to the book, on the forge.") }
        ],
        Setup = """
            forge classe/carnet
            @formateur
            $ git config --global user.name "Claire Petit"
            $ git config --global user.email claire.petit@lycee.example
            $ git config --global init.defaultBranch main
            mkdir carnet
            $ cd carnet
            $ git init
            write index.html <h1>Carnet de recettes</h1>\n
            $ git add index.html
            $ git commit -m "Sommaire du carnet"
            $ git remote add origin git@gitlab.example:classe/carnet.git
            $ git push -u origin main
            @alice
            $ git config --global user.name "Alice Martin"
            $ git config --global user.email alice@lycee.example
            $ git config --global init.defaultBranch main
            $ ssh-keygen -q -N "" -f ~/.ssh/id_ed25519
            key
            trust gitlab.example
            @bob
            $ git config --global user.name "Bob Durand"
            $ git config --global user.email bob@lycee.example
            $ git config --global init.defaultBranch main
            $ ssh-keygen -q -N "" -f ~/.ssh/id_ed25519
            key
            trust gitlab.example
            """,
        Objectives =
        [
            O("desserts", 2, L("desserts.html est sur la forge", "desserts.html is on the forge"),
                L("Un commit ne quitte le poste qu'envoyé.", "A commit leaves the workstation only when sent."),
                new SmagxCheck { Type = SmagxCheckType.ForgeFile, Project = "classe/carnet", Branch = "main", File = "desserts.html" }),
            O("entrees", 2, L("entrees.html est sur la forge", "entrees.html is on the forge"),
                L("Un commit ne quitte le poste qu'envoyé.", "A commit leaves the workstation only when sent."),
                new SmagxCheck { Type = SmagxCheckType.ForgeFile, Project = "classe/carnet", Branch = "main", File = "entrees.html" }),
            O("ajour-alice", 1, L("Le poste d'Alice est à jour", "Alice's workstation is up to date"),
                L("Le poste et la forge pointent-ils sur le même commit ?", "Do the workstation and the forge point to the same commit?"),
                new SmagxCheck { Type = SmagxCheckType.Synced, Role = "alice", Repo = "projet/carnet", Branch = "main", Project = "classe/carnet" }),
            O("ajour-bob", 1, L("Le poste de Bob est à jour", "Bob's workstation is up to date"),
                L("Le poste et la forge pointent-ils sur le même commit ?", "Do the workstation and the forge point to the same commit?"),
                new SmagxCheck { Type = SmagxCheckType.Synced, Role = "bob", Repo = "projet/carnet", Branch = "main", Project = "classe/carnet" })
        ]
    };
}
