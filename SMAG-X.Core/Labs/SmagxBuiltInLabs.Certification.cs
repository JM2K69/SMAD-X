using SMADX.Models;

namespace SMAGX.Labs;

/// <summary>
/// Le parcours vers la certification GitHub Foundations : sept étapes qui se pratiquent sur la forge simulée, avec des
/// questions, puis un examen blanc (<see cref="CertMockExam"/>). Les questions sont écrites pour SMAG-X d'après le
/// programme public de l'examen ; aucune ne vient de l'examen. Les mots de GitHub restent en anglais : l'examen n'existe
/// pas en français.
/// </summary>
public static partial class SmagxBuiltInLabs
{
    private const string GitHub = "github.example";

    // Le poste de l'élève : identité, clé SSH connue de GitHub, serveur accepté
    private const string Connected = Identity + """

        $ ssh-keygen -q -N "" -f ~/.ssh/id_ed25519
        key
        trust github.example
        """;

    // Le dépôt publié par le formateur : {0} le dossier et le projet
    private static string Published(string project, string files) => $"""
        forge github.example:classe/{project}
        @formateur
        $ git config --global user.name "Claire Petit"
        $ git config --global user.email claire.petit@lycee.example
        $ git config --global init.defaultBranch main
        mkdir {project}
        $ cd {project}
        $ git init
        {files}
        $ git add .
        $ git commit -m "Première version"
        $ git remote add origin git@github.example:classe/{project}.git
        $ git push -u origin main

        """;

    // Camille, une collègue : son poste, son clone
    private static string Camille(string project) => $"""
        @camille
        $ git config --global user.name "Camille Roy"
        $ git config --global user.email camille.roy@lycee.example
        $ git clone git@github.example:classe/{project}.git
        $ cd {project}

        """;

    // ─── Les questions ──────────────────────────────────────────────────────

    /// <summary>Une question à une bonne réponse, la <paramref name="right"/>-ième (à partir de 0).</summary>
    private static LabQuestion One(string id, LocalizedText title, LocalizedText why, int right, params (string Fr, string En)[] choices) =>
        Question(id, LabQuestionKind.SingleChoice, title, why, choices.Select((c, i) => (c, i == right)));

    /// <summary>Une question à plusieurs bonnes réponses, repérées à partir de 0 ; une réponse incomplète rapporte une part des points.</summary>
    private static LabQuestion Many(string id, LocalizedText title, LocalizedText why, int[] right, params (string Fr, string En)[] choices)
    {
        var question = Question(id, LabQuestionKind.MultipleChoice, title, why, choices.Select((c, i) => (c, right.Contains(i))));
        question.Points = 2;
        question.Partial = true;
        return question;
    }

    /// <summary>Une affirmation, vraie ou fausse.</summary>
    private static LabQuestion Fact(string id, LocalizedText title, LocalizedText why, bool right) =>
        new()
        {
            Id = id, Kind = LabQuestionKind.TrueFalse, Title = title, Explanation = why,
            Choices = [new LabChoice { Id = "yes", Text = L("Vrai", "True"), Correct = right }, new LabChoice { Id = "no", Text = L("Faux", "False"), Correct = !right }]
        };

    /// <summary>Une association ; les propositions sont rangées par ordre alphabétique, elles ne suivent donc pas les éléments.</summary>
    private static LabQuestion Match(string id, LocalizedText title, LocalizedText why, params (string Fr, string En, string MatchFr, string MatchEn)[] pairs)
    {
        var ordered = pairs.Select(p => (p.MatchFr, p.MatchEn)).Distinct().OrderBy(m => m.MatchEn, StringComparer.Ordinal).ToList();
        string Letter((string, string) match) => ((char)('a' + ordered.IndexOf(match))).ToString();
        return new LabQuestion
        {
            Id = id, Kind = LabQuestionKind.Matching, Title = title, Explanation = why, Points = 2, Partial = true,
            Choices = ordered.Select(m => new LabChoice { Id = Letter(m), Text = L(m.MatchFr, m.MatchEn) }).ToList(),
            Prompts = pairs.Select((p, i) => new LabPrompt { Id = $"p{i + 1}", Text = L(p.Fr, p.En), Match = Letter((p.MatchFr, p.MatchEn)) }).ToList()
        };
    }

    private static LabQuestion Question(string id, LabQuestionKind kind, LocalizedText title, LocalizedText why, IEnumerable<((string Fr, string En) Text, bool Correct)> choices) => new()
    {
        Id = id, Kind = kind, Title = title, Explanation = why,
        Choices = choices.Select((c, i) => new LabChoice { Id = ((char)('a' + i)).ToString(), Text = L(c.Text.Fr, c.Text.En), Correct = c.Correct }).ToList()
    };

    private static SmagxCheck OnForge(SmagxCheckType type, string project, string branch, string? file = null, string? text = null) =>
        new() { Type = type, Host = GitHub, Project = "classe/" + project, Branch = branch, File = file, Text = text };

    // ─── 1. Git et GitHub ───────────────────────────────────────────────────

    public static SmagxLab CertGitAndGitHub() => new()
    {
        Id = "certification-git-et-github",
        Track = CertificationTrack,
        Step = 1,
        Level = LabLevel.Beginner,
        DurationMinutes = 30,
        Title = L("Git et GitHub", "Git and GitHub"),
        Statement = L(
            """
            # Git et GitHub

            Première étape vers la certification **GitHub Foundations** : ce que fait Git sur votre poste, et ce que GitHub y ajoute.

            Un projet vide, `classe/club-photo`, vous attend sur **github.example**. Votre clé SSH y est déjà enregistrée.

            ## Votre mission

            1. Dans le dossier `projet`, créez un dépôt et un premier commit avec un fichier `README.md`, sur la branche `main`.
            2. Reliez le dépôt au projet : `git@github.example:classe/club-photo.git`, puis publiez `main`.
            3. Créez une branche `a-propos`, ajoutez-y un fichier `a-propos.md`, et publiez-la aussi.
            4. Répondez aux questions.

            Sur la carte **Forge**, ouvrez le projet avant et après chaque `git push` : tant que vous n'avez rien poussé, GitHub ne sait rien de vos commits.
            """,
            """
            # Git and GitHub

            First step towards the **GitHub Foundations** certification: what Git does on your workstation, and what GitHub adds to it.

            An empty project, `classe/club-photo`, is waiting for you on **github.example**. Your SSH key is already registered there.

            ## Your mission

            1. In the `projet` folder, create a repository and a first commit with a `README.md` file, on the `main` branch.
            2. Connect the repository to the project: `git@github.example:classe/club-photo.git`, then publish `main`.
            3. Create an `a-propos` branch, add an `a-propos.md` file to it, and publish it too.
            4. Answer the questions.

            On the **Forge** card, open the project before and after each `git push`: until you push, GitHub knows nothing about your commits.
            """),
        Roles = [Me],
        Setup = "forge github.example:classe/club-photo\n@moi\n" + Connected,
        Objectives =
        [
            O("commit", 1, L("Un premier commit contient README.md", "A first commit contains README.md"),
                L("git init, puis git add et git commit.", "git init, then git add and git commit."),
                new SmagxCheck { Type = SmagxCheckType.FileInCommit, Role = "moi", Repo = "projet", Branch = "main", File = "README.md" }),
            O("origin", 1, L("origin désigne le projet sur GitHub", "origin points at the project on GitHub"),
                L("git remote add, avec l'adresse de l'énoncé.", "git remote add, with the address in the statement."),
                new SmagxCheck { Type = SmagxCheckType.Remote, Role = "moi", Repo = "projet", Remote = "origin", Host = GitHub, Project = "classe/club-photo" }),
            O("main", 2, L("main est publiée sur GitHub", "main is published on GitHub"),
                L("git push -u origin main.", "git push -u origin main."),
                OnForge(SmagxCheckType.ForgeFile, "club-photo", "main", "README.md")),
            O("branche", 2, L("La branche a-propos est sur GitHub, avec son fichier", "The a-propos branch is on GitHub, with its file"),
                L("Une branche se publie à part : pousser main n'emporte pas les autres.", "A branch is published on its own: pushing main does not take the others along."),
                OnForge(SmagxCheckType.ForgeFile, "club-photo", "a-propos", "a-propos.md"))
        ],
        Questions =
        [
            One("q1", L("Quelle différence y a-t-il entre Git et GitHub ?", "What is the difference between Git and GitHub?"),
                L("Git est un logiciel de gestion de versions qui travaille sur votre poste, même sans réseau. GitHub héberge des dépôts Git et y ajoute la collaboration : issues, pull requests, Actions.",
                  "Git is version control software that works on your computer, even offline. GitHub hosts Git repositories and adds collaboration: issues, pull requests, Actions."), 1,
                ("GitHub est la version graphique de Git", "GitHub is the graphical version of Git"),
                ("Git gère les versions ; GitHub héberge des dépôts Git et ajoute la collaboration", "Git manages versions; GitHub hosts Git repositories and adds collaboration"),
                ("Git ne fonctionne que connecté à GitHub", "Git only works when connected to GitHub"),
                ("Git est réservé aux projets privés, GitHub aux projets publics", "Git is for private projects, GitHub for public ones")),
            One("q2", L("Pourquoi dit-on que Git est un système « distribué » ?", "Why is Git called a \"distributed\" system?"),
                L("Chaque clone contient tout l'historique : on peut valider, comparer et créer des branches sans serveur, et chaque copie peut servir de sauvegarde.",
                  "Every clone holds the whole history: you can commit, compare and branch without a server, and any copy can serve as a backup."), 2,
                ("Parce que les fichiers sont répartis sur plusieurs serveurs", "Because the files are spread over several servers"),
                ("Parce qu'un serveur central verrouille les fichiers en cours de modification", "Because a central server locks the files being edited"),
                ("Parce que chaque clone contient tout l'historique du dépôt", "Because every clone holds the whole history of the repository"),
                ("Parce que chaque branche vit sur une machine différente", "Because each branch lives on a different machine")),
            Match("q3", L("Associez chaque mot à ce qu'il désigne.", "Match each word with what it means."),
                L("Un commit fige l'état du projet ; une branche est une ligne de travail, donc de commits ; le dépôt contient les deux.", "A commit freezes the state of the project; a branch is a line of work, so of commits; the repository holds both."),
                ("repository", "repository", "le projet, ses fichiers et tout leur historique", "the project, its files and their whole history"),
                ("commit", "commit", "un instantané du projet, avec un auteur et un message", "a snapshot of the project, with an author and a message"),
                ("branch", "branch", "une ligne de travail indépendante", "an independent line of work"),
                ("remote", "remote", "l'adresse d'une autre copie du dépôt", "the address of another copy of the repository")),
            Many("q4", L("Que permet la gestion de versions ? (plusieurs réponses)", "What does version control make possible? (several answers)"),
                L("Elle garde qui a changé quoi, quand et pourquoi, et permet de revenir en arrière. Elle ne corrige pas les erreurs et n'exécute rien par elle-même.",
                  "It keeps who changed what, when and why, and lets you go back. It does not fix mistakes and runs nothing by itself."), [0, 2],
                ("Savoir qui a modifié une ligne, et quand", "Knowing who changed a line, and when"),
                ("Corriger les erreurs du code automatiquement", "Fixing the errors in the code automatically"),
                ("Revenir à un état antérieur du projet", "Going back to an earlier state of the project"),
                ("Publier le site à chaque enregistrement d'un fichier", "Publishing the site each time a file is saved")),
            One("q5", L("Vous avez fait trois commits sur `main`, sans git push. Que voit une collègue sur GitHub ?", "You made three commits on `main`, without git push. What does a colleague see on GitHub?"),
                L("Un commit est local. GitHub ne le reçoit qu'au moment du git push.", "A commit is local. GitHub only receives it when you git push."), 3,
                ("Les trois commits, en attente de validation", "The three commits, waiting for approval"),
                ("Seulement le dernier commit", "Only the last commit"),
                ("Les fichiers modifiés, sans les messages", "The changed files, without the messages"),
                ("Rien de nouveau", "Nothing new")),
            Match("q6", L("Quel type de compte ou d'offre convient ?", "Which kind of account or plan fits?"),
                L("Une personne a un compte personnel ; une organisation réunit des personnes et des dépôts ; un compte enterprise gère plusieurs organisations.", "A person has a personal account; an organization brings people and repositories together; an enterprise account manages several organizations."),
                ("Vous connecter et apparaître comme auteur de vos commits", "Signing in and authoring your commits", "personal account", "personal account"),
                ("Partager des dépôts entre les équipes d'une association", "Sharing repositories between the teams of a non-profit", "organization", "organization"),
                ("Appliquer les mêmes règles à plusieurs organisations d'un groupe", "Applying the same policies to several organizations of a group", "enterprise account", "enterprise account"))
        ]
    };

    // ─── 2. GitHub Flow ─────────────────────────────────────────────────────

    public static SmagxLab CertGitHubFlow() => new()
    {
        Id = "certification-github-flow",
        Track = CertificationTrack,
        Step = 2,
        Level = LabLevel.Beginner,
        DurationMinutes = 30,
        Title = L("GitHub Flow", "GitHub Flow"),
        Statement = L(
            """
            # GitHub Flow

            GitHub Flow tient en peu de mots : une branche courte, des commits, une *pull request*, une relecture, une fusion, puis on supprime la branche. `main` reste toujours utilisable.

            La médiathèque publie ses horaires dans `classe/mediatheque`, sur **github.example**.

            ## Votre mission

            1. Clonez `git@github.example:classe/mediatheque.git`.
            2. Sur une branche `horaires`, ajoutez une ligne `Samedi : 9 h - 17 h` à `horaires.md`, validez et publiez la branche.
            3. Sur la carte **Forge**, ouvrez le projet, onglet **Pull requests** : créez une pull request de `horaires` vers `main`, relisez ses changements, puis fusionnez-la.
            4. Sur votre poste, ramenez `main` à jour.
            5. La branche `ete`, fusionnée depuis des mois, traîne encore sur GitHub : supprimez-la.
            6. Répondez aux questions.
            """,
            """
            # GitHub Flow

            GitHub Flow fits in a few words: a short branch, commits, a *pull request*, a review, a merge, then the branch is deleted. `main` always stays usable.

            The library publishes its opening hours in `classe/mediatheque`, on **github.example**.

            ## Your mission

            1. Clone `git@github.example:classe/mediatheque.git`.
            2. On a `horaires` branch, add a line `Samedi : 9 h - 17 h` to `horaires.md`, commit and publish the branch.
            3. On the **Forge** card, open the project, **Pull requests** tab: create a pull request from `horaires` to `main`, read its changes, then merge it.
            4. On your workstation, bring `main` up to date.
            5. The `ete` branch, merged months ago, still lingers on GitHub: delete it.
            6. Answer the questions.
            """),
        Roles = [Me],
        Setup = Published("mediatheque", """
            write README.md # Médiathèque\n
            write horaires.md # Horaires\n\nMardi : 14 h - 18 h\n
            """) + """
            $ git switch -c ete
            append horaires.md Juillet : fermé le lundi\n
            $ git commit -am "Horaires d'été"
            $ git push -u origin ete
            $ git switch main
            $ git merge ete
            $ git push
            @moi

            """ + Connected,
        Objectives =
        [
            O("clone", 1, L("Le dépôt est sur votre poste", "The repository is on your workstation"),
                L("git clone, avec l'adresse SSH.", "git clone, with the SSH address."),
                new SmagxCheck { Type = SmagxCheckType.Repository, Role = "moi", Repo = "projet/mediatheque" }),
            O("demande", 2, L("Vous avez ouvert une pull request pour horaires", "You opened a pull request for horaires"),
                L("La branche doit être sur GitHub avant : git push -u origin horaires.", "The branch must be on GitHub first: git push -u origin horaires."),
                new SmagxCheck { Type = SmagxCheckType.ForgePullRequest, Role = "moi", Host = GitHub, Project = "classe/mediatheque", Branch = "horaires" }),
            O("fusion", 2, L("La pull request est fusionnée", "The pull request is merged"),
                L("Le bouton de fusion est au bas de la pull request.", "The merge button is at the bottom of the pull request."),
                new SmagxCheck { Type = SmagxCheckType.ForgePullRequest, Host = GitHub, Project = "classe/mediatheque", Branch = "horaires", State = SmagxForgeState.Merged }),
            O("samedi", 1, L("Les horaires du samedi sont dans main, sur GitHub", "Saturday's hours are in main, on GitHub"),
                L("Le fichier modifié est horaires.md.", "The file to change is horaires.md."),
                OnForge(SmagxCheckType.ForgeFile, "mediatheque", "main", "horaires.md", "Samedi : 9 h - 17 h")),
            O("a-jour", 1, L("Votre main est à jour", "Your main is up to date"),
                L("La fusion s'est faite sur GitHub : votre poste l'ignore jusqu'au prochain git pull, sur main.", "The merge happened on GitHub: your workstation does not know until the next git pull, on main."),
                new SmagxCheck { Type = SmagxCheckType.Synced, Role = "moi", Repo = "projet/mediatheque", Host = GitHub, Project = "classe/mediatheque", Branch = "main" }),
            O("menage", 1, L("La branche ete a disparu de GitHub", "The ete branch is gone from GitHub"),
                L("git push origin --delete, suivi du nom de la branche.", "git push origin --delete, followed by the branch name."),
                new SmagxCheck { Type = SmagxCheckType.ForgeBranch, Host = GitHub, Project = "classe/mediatheque", Branch = "ete", Not = true })
        ],
        Questions =
        [
            One("q1", L("Dans GitHub Flow, quelle est la première chose à faire pour corriger une faute ?", "In GitHub Flow, what is the first thing to do to fix a typo?"),
                L("Tout changement, même petit, part d'une branche : main reste utilisable pendant le travail.", "Every change, however small, starts from a branch: main stays usable during the work."), 0,
                ("Créer une branche au nom parlant", "Create a branch with a meaningful name"),
                ("Ouvrir une pull request vide", "Open an empty pull request"),
                ("Pousser la correction sur main", "Push the fix to main"),
                ("Créer une étiquette (tag)", "Create a tag")),
            One("q2", L("Que fait `git pull` ?", "What does `git pull` do?"),
                L("git pull enchaîne git fetch (télécharger les commits) et l'intégration dans la branche courante. git fetch seul ne change pas vos fichiers.", "git pull runs git fetch (downloading the commits), then integrates them into the current branch. git fetch alone does not change your files."), 2,
                ("Il envoie vos commits à GitHub", "It sends your commits to GitHub"),
                ("Il ouvre une pull request", "It opens a pull request"),
                ("Il récupère les commits distants et les intègre à la branche courante", "It fetches the remote commits and integrates them into the current branch"),
                ("Il télécharge les commits sans toucher à la branche courante", "It downloads the commits without touching the current branch")),
            Match("q3", L("Associez chaque façon de fusionner à son résultat sur `main`.", "Match each merge method with its result on `main`."),
                L("Merge garde tout et ajoute un commit de fusion ; squash résume la branche en un commit ; rebase recopie les commits un à un, sans commit de fusion.", "Merge keeps everything and adds a merge commit; squash sums the branch up in one commit; rebase copies the commits one by one, without a merge commit."),
                ("Create a merge commit", "Create a merge commit", "tous les commits, plus un commit à deux parents", "all the commits, plus a commit with two parents"),
                ("Squash and merge", "Squash and merge", "un seul commit pour toute la branche", "a single commit for the whole branch"),
                ("Rebase and merge", "Rebase and merge", "les commits recopiés un à un, sans commit de fusion", "the commits copied one by one, without a merge commit")),
            Fact("q4", L("On peut encore ajouter des commits à une branche dont la pull request est ouverte.", "You can still add commits to a branch whose pull request is open."),
                L("Un nouveau git push sur la branche met la pull request à jour : c'est ainsi qu'on répond à une relecture.", "A new git push on the branch updates the pull request: that is how you respond to a review."), true),
            One("q5", L("À quoi sert une *draft pull request* ?", "What is a draft pull request for?"),
                L("Elle montre un travail en cours et ouvre la discussion ; elle ne peut pas être fusionnée tant qu'elle n'est pas marquée « Ready for review ».", "It shows work in progress and opens the discussion; it cannot be merged until marked \"Ready for review\"."), 1,
                ("À fusionner sans relecture", "To merge without a review"),
                ("À montrer un travail en cours, qui ne peut pas encore être fusionné", "To show work in progress, which cannot be merged yet"),
                ("À enregistrer des changements sans créer de branche", "To save changes without creating a branch"),
                ("À cacher les changements aux autres membres du dépôt", "To hide the changes from the other members of the repository")),
            One("q6", L("La fusion de votre pull request est refusée : « This branch has conflicts ». Pourquoi ?", "Your pull request cannot be merged: \"This branch has conflicts\". Why?"),
                L("Les deux branches ont changé les mêmes lignes : Git ne choisit pas à votre place. On intègre main dans la branche, on règle le conflit, et on pousse.", "Both branches changed the same lines: Git does not choose for you. Bring main into the branch, resolve the conflict, and push."), 3,
                ("La branche est trop ancienne", "The branch is too old"),
                ("La branche contient trop de commits", "The branch has too many commits"),
                ("Deux pull requests sont ouvertes en même temps", "Two pull requests are open at the same time"),
                ("Les mêmes lignes ont changé dans les deux branches", "The same lines changed in both branches"))
        ]
    };

    // ─── 3. Un dépôt bien tenu ──────────────────────────────────────────────

    public static SmagxLab CertRepository() => new()
    {
        Id = "certification-depot-bien-tenu",
        Track = CertificationTrack,
        Step = 3,
        Level = LabLevel.Beginner,
        DurationMinutes = 30,
        Title = L("Un dépôt bien tenu", "A well-kept repository"),
        Statement = L(
            """
            # Un dépôt bien tenu

            Le programme de `classe/meteo` fonctionne, mais personne n'ose y contribuer : pas de présentation, pas de licence, et on ne sait pas à qui s'adresser. GitHub reconnaît certains fichiers à leur nom et les met en avant.

            ## Votre mission

            Clonez `git@github.example:classe/meteo.git`, ajoutez ces fichiers et publiez-les sur `main` :

            - `README.md` : un titre Markdown (`# Station météo`) et une liste à puces ;
            - `LICENSE` : le nom de la licence, `MIT License` (dans un vrai projet, son texte complet) ;
            - `CONTRIBUTING.md` : comment proposer un changement ;
            - `SECURITY.md` : comment signaler une faille, sans la rendre publique ;
            - `.github/CODEOWNERS` : une ligne qui confie tous les fichiers (`*`) à `@camille`.

            Puis répondez aux questions.
            """,
            """
            # A well-kept repository

            The program in `classe/meteo` works, but nobody dares to contribute: no introduction, no license, and no way to know whom to talk to. GitHub recognizes certain files by their name and puts them forward.

            ## Your mission

            Clone `git@github.example:classe/meteo.git`, add these files and publish them on `main`:

            - `README.md`: a Markdown title (`# Station météo`) and a bulleted list;
            - `LICENSE`: the name of the license, `MIT License` (in a real project, its full text);
            - `CONTRIBUTING.md`: how to propose a change;
            - `SECURITY.md`: how to report a vulnerability without making it public;
            - `.github/CODEOWNERS`: one line that entrusts every file (`*`) to `@camille`.

            Then answer the questions.
            """),
        Roles = [Me],
        Setup = Published("meteo", "write meteo.py print('18 °C')\\n") + "@moi\n" + Connected,
        Objectives =
        [
            O("readme", 1, L("README.md présente le projet", "README.md introduces the project"),
                L("En Markdown, un titre commence par # et une espace.", "In Markdown, a title starts with # and a space."),
                OnForge(SmagxCheckType.ForgeFile, "meteo", "main", "README.md", "# Station météo")),
            O("licence", 1, L("LICENSE nomme la licence MIT", "LICENSE names the MIT license"),
                L("Le fichier s'appelle LICENSE, sans extension ici.", "The file is called LICENSE, without an extension here."),
                OnForge(SmagxCheckType.ForgeFile, "meteo", "main", "LICENSE", "MIT License")),
            O("contribuer", 1, L("CONTRIBUTING.md est publié", "CONTRIBUTING.md is published"),
                L("À la racine du dépôt.", "At the root of the repository."),
                OnForge(SmagxCheckType.ForgeFile, "meteo", "main", "CONTRIBUTING.md")),
            O("securite", 1, L("SECURITY.md est publié", "SECURITY.md is published"),
                L("À la racine du dépôt.", "At the root of the repository."),
                OnForge(SmagxCheckType.ForgeFile, "meteo", "main", "SECURITY.md")),
            O("responsable", 2, L("CODEOWNERS confie tout à @camille", "CODEOWNERS entrusts everything to @camille"),
                L("Un motif de fichiers, une espace, puis les comptes : le fichier va dans le dossier .github.", "A file pattern, a space, then the accounts: the file goes in the .github folder."),
                OnForge(SmagxCheckType.ForgeFile, "meteo", "main", ".github/CODEOWNERS", "* @camille"))
        ],
        Questions =
        [
            Match("q1", L("Quel fichier répond à quelle question ?", "Which file answers which question?"),
                L("GitHub affiche le README en page d'accueil, propose CONTRIBUTING à qui ouvre une issue ou une pull request, et SECURITY dans l'onglet Security and quality (l'ancien onglet Security).", "GitHub shows the README on the home page, offers CONTRIBUTING to anyone opening an issue or a pull request, and SECURITY in the Security and quality tab (formerly Security)."),
                ("À quoi sert ce projet ?", "What is this project for?", "README", "README"),
                ("Ai-je le droit de le réutiliser ?", "Am I allowed to reuse it?", "LICENSE", "LICENSE"),
                ("Comment proposer un changement ?", "How do I propose a change?", "CONTRIBUTING", "CONTRIBUTING"),
                ("Où signaler une faille ?", "Where do I report a vulnerability?", "SECURITY", "SECURITY"),
                ("Qui doit relire ce dossier ?", "Who must review this folder?", "CODEOWNERS", "CODEOWNERS")),
            One("q2", L("Un dépôt public n'a pas de fichier de licence. Que peut en faire un visiteur ?", "A public repository has no license file. What may a visitor do with it?"),
                L("Public ne veut pas dire libre : sans licence, le droit d'auteur s'applique et l'auteur garde tous ses droits. On peut lire le code, et le dupliquer (fork) sur GitHub, mais pas le réutiliser librement.", "Public does not mean open source: without a license, copyright applies and the author keeps all rights. You may read the code, and fork it on GitHub, but not reuse it freely."), 2,
                ("Tout, puisqu'il est public", "Anything, since it is public"),
                ("L'utiliser, à condition de citer l'auteur", "Use it, provided the author is credited"),
                ("Le lire, sans droit de le réutiliser librement", "Read it, without the right to reuse it freely"),
                ("Rien, GitHub en bloque la lecture", "Nothing, GitHub blocks reading it")),
            One("q3", L("Que fait GitHub d'une ligne `/docs/ @camille` dans CODEOWNERS ?", "What does GitHub do with a `/docs/ @camille` line in CODEOWNERS?"),
                L("CODEOWNERS désigne des relecteurs : leur relecture est demandée quand une pull request touche ces fichiers. Il ne donne pas de droit d'accès : Camille doit déjà pouvoir écrire dans le dépôt.", "CODEOWNERS names reviewers: their review is requested when a pull request touches those files. It grants no access: Camille must already have write access to the repository."), 0,
                ("Il demande la relecture de Camille quand une pull request touche ce dossier", "It requests Camille's review when a pull request touches that folder"),
                ("Il interdit ce dossier aux autres comptes", "It closes that folder to the other accounts"),
                ("Il donne à Camille le rôle Admin", "It gives Camille the Admin role"),
                ("Il ajoute Camille comme auteur des commits", "It adds Camille as an author of the commits")),
            One("q4", L("Vous démarrez souvent des projets avec la même arborescence. Que choisir ?", "You often start projects with the same folder structure. What should you choose?"),
                L("Un template repository sert de modèle : le nouveau dépôt reprend les fichiers sans l'historique. Un fork reste lié au projet d'origine, pour y contribuer.", "A template repository is a model: the new repository takes the files without the history. A fork stays linked to the original project, to contribute to it."), 1,
                ("Un fork du premier projet à chaque fois", "A fork of the first project each time"),
                ("Un template repository", "A template repository"),
                ("Une branche par projet", "One branch per project"),
                ("Un gist", "A gist")),
            Many("q5", L("Que montre l'onglet Insights d'un dépôt ? (plusieurs réponses)", "What does a repository's Insights tab show? (several answers)"),
                L("Pulse résume l'activité, Contributors compte les contributions, Traffic les visites et les clones (pour qui peut écrire dans le dépôt), Dependency graph les dépendances. Les droits se règlent dans Settings.", "Pulse sums up the activity, Contributors counts the contributions, Traffic the visits and clones (for people with write access), Dependency graph the dependencies. Access is managed in Settings."), [0, 1, 3],
                ("L'activité récente (Pulse)", "Recent activity (Pulse)"),
                ("Les dépendances du projet (Dependency graph)", "The project's dependencies (Dependency graph)"),
                ("Les mots de passe des collaborateurs", "The collaborators' passwords"),
                ("Les visites et les clones (Traffic)", "Visits and clones (Traffic)")),
            Match("q6", L("Associez l'écriture Markdown à son effet dans une issue GitHub.", "Match the Markdown with its effect in a GitHub issue."),
                L("Le croisillon suivi d'une espace fait un titre ; suivi d'un numéro, il fait un lien vers l'issue ou la pull request.", "A hash followed by a space makes a title; followed by a number, it links to the issue or pull request."),
                ("`## Étapes`", "`## Steps`", "un titre", "a title"),
                ("`- [ ] tester`", "`- [ ] test`", "une case à cocher", "a checkbox"),
                ("`#12`", "`#12`", "un lien vers une issue ou une pull request", "a link to an issue or a pull request"),
                ("`@camille`", "`@camille`", "une notification envoyée à une personne", "a notification sent to a person"))
        ]
    };

    // ─── 4. Collaborer ──────────────────────────────────────────────────────

    public static SmagxLab CertCollaborate() => new()
    {
        Id = "certification-collaborer",
        Track = CertificationTrack,
        Step = 4,
        Level = LabLevel.Intermediate,
        DurationMinutes = 35,
        Title = L("Collaborer", "Collaborating"),
        Statement = L(
            """
            # Collaborer

            Le site du club de randonnée, `classe/randonnee`, a deux auteurs : vous et **Camille**. Dans `index.html`, le lien vers la page contact est cassé (`contcat.html`), et Camille attend votre relecture.

            ## Votre mission

            1. Ouvrez une **issue** dont le titre contient le mot « contact », qui décrit le problème.
            2. Clonez `git@github.example:classe/randonnee.git`. Sur une branche `lien-contact`, corrigez le lien en `contact.html`, validez et publiez.
            3. Ouvrez une **pull request** dont la description contient `Closes #` suivi du numéro de votre issue. Fusionnez-la, puis regardez l'issue : elle s'est fermée toute seule.
            4. Relisez la pull request de Camille : si elle vous convient, approuvez-la et fusionnez-la.
            5. Répondez aux questions.
            """,
            """
            # Collaborating

            The hiking club's site, `classe/randonnee`, has two authors: you and **Camille**. In `index.html`, the link to the contact page is broken (`contcat.html`), and Camille is waiting for your review.

            ## Your mission

            1. Open an **issue** whose title contains the word "contact", describing the problem.
            2. Clone `git@github.example:classe/randonnee.git`. On a `lien-contact` branch, fix the link to `contact.html`, commit and publish.
            3. Open a **pull request** whose description contains `Closes #` followed by the number of your issue. Merge it, then look at the issue: it closed by itself.
            4. Review Camille's pull request: if it suits you, approve it and merge it.
            5. Answer the questions.
            """),
        Roles = [Me],
        Setup = Published("randonnee", """
            write index.html <h1>Club de randonnée</h1>\n<a href="contcat.html">Contact</a>\n
            write contact.html <p>club@lycee.example</p>\n
            write sorties.html <h1>Sorties</h1>\n
            """) + Camille("randonnee") + """
            $ git switch -c sortie-avril
            append sorties.html <p>12 avril : le lac</p>\n
            $ git commit -am "Sortie d'avril"
            $ git push -u origin sortie-avril
            pull github.example:classe/randonnee sortie-avril main Sortie d'avril\nLa date est confirmée. Une relecture, s'il vous plaît ?
            @moi

            """ + Connected,
        Objectives =
        [
            O("issue", 1, L("Une issue décrit le lien cassé", "An issue describes the broken link"),
                L("Carte Forge, onglet Issues du projet.", "Forge card, Issues tab of the project."),
                new SmagxCheck { Type = SmagxCheckType.ForgeIssue, Host = GitHub, Project = "classe/randonnee", Text = "contact" }),
            O("lien", 1, L("Le lien est corrigé dans main, sur GitHub", "The link is fixed in main, on GitHub"),
                L("La ligne à corriger est dans index.html.", "The line to fix is in index.html."),
                OnForge(SmagxCheckType.ForgeFile, "randonnee", "main", "index.html", "href=\"contact.html\"")),
            O("fermee", 2, L("La fusion a fermé l'issue", "The merge closed the issue"),
                L("Closes #1 dans la description de la pull request, avec le numéro de votre issue. Trop tard ? Rouvrez l'issue et refaites une pull request depuis la même branche, avec un nouveau commit.",
                  "Closes #1 in the pull request's description, with the number of your issue. Too late? Reopen the issue and make a new pull request from the same branch, with a new commit."),
                new SmagxCheck { Type = SmagxCheckType.ForgeIssue, Host = GitHub, Project = "classe/randonnee", Text = "contact", State = SmagxForgeState.Closed, Branch = "lien-contact" }),
            O("relecture", 2, L("Vous avez approuvé la pull request de Camille", "You approved Camille's pull request"),
                L("Lisez ses changements, puis le bouton Approuver.", "Read its changes, then the Approve button."),
                new SmagxCheck { Type = SmagxCheckType.ForgeReview, Role = "moi", Host = GitHub, Project = "classe/randonnee", Branch = "sortie-avril", State = SmagxForgeState.Approved }),
            O("fusion", 1, L("La pull request de Camille est fusionnée", "Camille's pull request is merged"),
                L("Une fois approuvée.", "Once approved."),
                new SmagxCheck { Type = SmagxCheckType.ForgePullRequest, Host = GitHub, Project = "classe/randonnee", Branch = "sortie-avril", State = SmagxForgeState.Merged })
        ],
        Questions =
        [
            Match("q1", L("Où porter chaque sujet ?", "Where does each topic belong?"),
                L("Une issue suit un travail à faire ; une discussion accueille les questions ouvertes ; une pull request propose un changement précis ; un wiki garde la documentation longue.", "An issue tracks work to be done; a discussion hosts open questions; a pull request proposes a specific change; a wiki keeps long documentation."),
                ("Le bouton Envoyer ne répond plus", "The Send button no longer responds", "issue", "issue"),
                ("Quelles idées pour la prochaine version ?", "Any ideas for the next version?", "discussion", "discussion"),
                ("Voici le code qui corrige le bouton", "Here is the code that fixes the button", "pull request", "pull request"),
                ("Le guide d'installation, en dix pages", "The ten-page installation guide", "wiki", "wiki")),
            Many("q2", L("Quels textes, dans la description d'une pull request vers la branche par défaut, ferment l'issue 7 à la fusion ? (plusieurs réponses)", "Which texts, in the description of a pull request to the default branch, close issue 7 when merged? (several answers)"),
                L("close, fix et resolve, avec leurs formes en -s et -d, ferment l'issue. Un simple #7 fait un lien, sans rien fermer.", "close, fix and resolve, with their -s and -d forms, close the issue. A plain #7 makes a link and closes nothing."), [0, 2],
                ("Fixes #7", "Fixes #7"),
                ("Voir #7", "See #7"),
                ("Resolves #7", "Resolves #7"),
                ("Ends #7", "Ends #7")),
            One("q3", L("Vous relisez une pull request : un point empêche la fusion. Quel avis donner ?", "You are reviewing a pull request: one point must block the merge. Which verdict should you give?"),
                L("Request changes dit clairement que la pull request ne doit pas être fusionnée en l'état ; Comment donne un avis sans se prononcer.", "Request changes clearly says the pull request must not be merged as it stands; Comment gives feedback without a verdict."), 2,
                ("Comment", "Comment"), ("Approve", "Approve"), ("Request changes", "Request changes"), ("Close pull request", "Close pull request")),
            One("q4", L("Trop de notifications d'un dépôt que vous suivez. Comment ne garder que les conversations qui vous concernent ?", "You get too many notifications from a repository you watch. How do you keep only the conversations that involve you?"),
                L("Le menu Watch offre Participating and @mentions, All Activity, Ignore et Custom. L'étoile (Star) ne règle pas les notifications.", "The Watch menu offers Participating and @mentions, All Activity, Ignore and Custom. Star does not control notifications."), 1,
                ("Retirer l'étoile (Unstar)", "Unstar the repository"),
                ("Watch, « Participating and @mentions »", "Watch, \"Participating and @mentions\""),
                ("Watch, « All Activity »", "Watch, \"All Activity\""),
                ("Quitter l'organisation", "Leave the organization")),
            One("q5", L("Quel service publie un site statique à partir des fichiers d'un dépôt ?", "Which service publishes a static site from the files of a repository?"),
                L("GitHub Pages publie du HTML, du CSS et du JavaScript. Un gist partage un extrait de code ; un wiki documente un dépôt.", "GitHub Pages publishes HTML, CSS and JavaScript. A gist shares a snippet of code; a wiki documents a repository."), 3,
                ("Gist", "Gist"), ("Wiki", "Wiki"), ("Codespaces", "Codespaces"), ("GitHub Pages", "GitHub Pages")),
            Fact("q6", L("Un *secret gist* n'est lisible que par son auteur.", "A secret gist can only be read by its author."),
                L("Il n'apparaît pas dans les recherches, mais quiconque a son adresse peut le lire : n'y mettez jamais de mot de passe.", "It does not appear in searches, but anyone with its address can read it: never put a password in it."), false)
        ]
    };
}
