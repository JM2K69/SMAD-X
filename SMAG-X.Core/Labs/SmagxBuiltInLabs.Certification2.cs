using SMADX.Models;

namespace SMAGX.Labs;

/// <summary>Le parcours de certification, étapes 5 à 7 : projets et communauté, automatiser, sécurité et administration.</summary>
public static partial class SmagxBuiltInLabs
{
    // ─── 5. Projets et communauté ───────────────────────────────────────────

    public static SmagxLab CertProjects() => new()
    {
        Id = "certification-projets-et-communaute",
        Track = CertificationTrack,
        Step = 5,
        Level = LabLevel.Intermediate,
        DurationMinutes = 25,
        Title = L("Projets et communauté", "Projects and community"),
        Statement = L(
            """
            # Projets et communauté

            Quatre issues attendent dans `classe/festival`, sans étiquette ni responsable : personne ne sait par quoi commencer. Trier les issues, c'est la moitié du travail d'un projet.

            ## Votre mission

            Tout se passe sur la carte **Forge**, dans le projet `classe/festival` :

            1. Créez l'étiquette (*label*) `bug` et le jalon (*milestone*) `ouverture`.
            2. « La carte ne s'affiche pas » est une panne : donnez-lui l'étiquette `bug`.
            3. « Billetterie en ligne » doit être prête pour l'ouverture : placez-la dans le jalon `ouverture`.
            4. « Programme du samedi » est pour vous : assignez-la-vous.
            5. « Plan absent de la page » décrit la même panne que la carte : laissez un commentaire qui renvoie à l'autre issue, puis fermez-la.
            6. Répondez aux questions.

            Dans SMAG-X, étiquettes et jalons se créent dans l'onglet **Réglages** du projet. Sur GitHub, c'est dans l'onglet Issues, boutons Labels et Milestones, et l'étiquette `bug` existe déjà. Les tableaux de **GitHub Projects** ne sont pas simulés : les questions en parlent.
            """,
            """
            # Projects and community

            Four issues are waiting in `classe/festival`, with neither label nor owner: nobody knows where to start. Triaging issues is half the work of a project.

            ## Your mission

            Everything happens on the **Forge** card, in the `classe/festival` project:

            1. Create the `bug` label and the `ouverture` milestone.
            2. "La carte ne s'affiche pas" (the map does not show) is a fault: give it the `bug` label.
            3. "Billetterie en ligne" (online ticketing) must be ready for the opening: put it in the `ouverture` milestone.
            4. "Programme du samedi" (Saturday's programme) is for you: assign it to yourself.
            5. "Plan absent de la page" (plan missing from the page) describes the same fault as the map: leave a comment that points to the other issue, then close it.
            6. Answer the questions.

            In SMAG-X, labels and milestones are created in the project's **Settings** tab. On GitHub, it is in the Issues tab, with the Labels and Milestones buttons, and the `bug` label already exists. The boards of **GitHub Projects** are not simulated: the questions cover them.
            """),
        Roles = [Me],
        Setup = Published("festival", "write index.html <h1>Festival</h1>\\n") + """
            @camille
            issue github.example:classe/festival La carte ne s'affiche pas\nSur téléphone, un cadre gris à la place de la carte.
            issue github.example:classe/festival Billetterie en ligne\nVendre les places sur le site.
            issue github.example:classe/festival Programme du samedi\nLes horaires des concerts.
            issue github.example:classe/festival Plan absent de la page\nJe ne vois pas le plan, seulement un cadre gris.
            @moi

            """ + Connected,
        Objectives =
        [
            O("bug", 2, L("L'issue de la carte porte l'étiquette bug", "The map issue has the bug label"),
                L("L'étiquette se crée dans les réglages du projet, puis se donne dans l'issue.", "The label is created in the project's settings, then given in the issue."),
                new SmagxCheck { Type = SmagxCheckType.ForgeIssue, Host = GitHub, Project = "classe/festival", Text = "La carte", Label = "bug" }),
            O("jalon", 2, L("La billetterie est dans le jalon ouverture", "Ticketing is in the ouverture milestone"),
                L("Le jalon se crée comme l'étiquette, dans les réglages.", "The milestone is created like the label, in the settings."),
                new SmagxCheck { Type = SmagxCheckType.ForgeIssue, Host = GitHub, Project = "classe/festival", Text = "Billetterie", Milestone = "ouverture" }),
            O("assignee", 1, L("Le programme vous est assigné", "The programme is assigned to you"),
                L("Dans l'issue, la liste des personnes assignées.", "In the issue, the list of assignees."),
                new SmagxCheck { Type = SmagxCheckType.ForgeIssue, Role = "moi", Host = GitHub, Project = "classe/festival", Text = "Programme", Assignee = "{login}" }),
            O("doublon", 1, L("Le doublon est fermé", "The duplicate is closed"),
                L("Commentez avec # et le numéro de l'autre issue, puis fermez.", "Comment with # and the number of the other issue, then close."),
                new SmagxCheck { Type = SmagxCheckType.ForgeIssue, Host = GitHub, Project = "classe/festival", Text = "Plan absent", State = SmagxForgeState.Closed }),
            O("carte", 0, L("L'issue de la carte reste ouverte", "The map issue stays open"),
                L("C'est le doublon qu'il faut fermer, pas la panne.", "The duplicate must be closed, not the fault."),
                new SmagxCheck { Type = SmagxCheckType.ForgeIssue, Host = GitHub, Project = "classe/festival", Text = "La carte", State = SmagxForgeState.Open }, guard: true)
        ],
        Questions =
        [
            Match("q1", L("Quel outil pour quel besoin ?", "Which tool for which need?"),
                L("L'étiquette classe, le jalon réunit ce qui vise une même échéance, l'assigné est responsable, la réponse enregistrée évite de retaper un message.", "A label sorts, a milestone gathers what aims at the same deadline, an assignee is responsible, a saved reply avoids retyping a message."),
                ("Classer les issues par nature", "Sorting issues by kind", "labels", "labels"),
                ("Suivre l'avancement vers une échéance", "Tracking progress towards a deadline", "milestone", "milestone"),
                ("Savoir qui s'en occupe", "Knowing who is on it", "assignee", "assignee"),
                ("Répondre souvent la même chose", "Often giving the same answer", "saved reply", "saved reply")),
            Match("q2", L("Associez chaque présentation (*layout*) de GitHub Projects à son usage.", "Match each GitHub Projects layout with its use."),
                L("Les trois présentations montrent les mêmes éléments : on passe de l'une à l'autre sans rien ressaisir.", "The three layouts show the same items: you switch between them without re-entering anything."),
                ("Trier et remplir des champs, comme dans un tableur", "Sorting and filling in fields, as in a spreadsheet", "table", "table"),
                ("Faire glisser des cartes de « Todo » à « Done »", "Dragging cards from \"Todo\" to \"Done\"", "board", "board"),
                ("Voir le travail sur un calendrier", "Seeing the work on a timeline", "roadmap", "roadmap")),
            One("q3", L("Dans GitHub Projects, comment faire passer un élément à « Done » dès que son issue est fermée ?", "In GitHub Projects, how do you move an item to \"Done\" as soon as its issue is closed?"),
                L("Un projet a des automatisations intégrées (built-in workflows) : statut à la fermeture ou à la fusion, ajout et archivage automatiques.", "A project has built-in workflows: status on close or merge, automatic adding and archiving."), 1,
                ("C'est impossible sans programme", "It is impossible without writing code"),
                ("Avec les workflows intégrés du projet", "With the project's built-in workflows"),
                ("En donnant l'étiquette « Done » à l'issue", "By giving the issue the \"Done\" label"),
                ("En créant un jalon « Done »", "By creating a \"Done\" milestone")),
            One("q4", L("Vous voulez corriger un projet open source où vous n'avez pas le droit d'écrire. Que faire ?", "You want to fix an open source project where you have no write access. What do you do?"),
                L("Le fork est votre copie sur GitHub : vous y poussez une branche, puis ouvrez une pull request vers le projet d'origine.", "A fork is your copy on GitHub: you push a branch to it, then open a pull request to the original project."), 0,
                ("Un fork, une branche, puis une pull request vers le projet d'origine", "A fork, a branch, then a pull request to the original project"),
                ("Un clone, puis git push sur le projet d'origine", "A clone, then git push to the original project"),
                ("Demander d'abord le rôle Admin", "Ask for the Admin role first"),
                ("Créer un template repository", "Create a template repository")),
            One("q5", L("Qu'est-ce que l'InnerSource ?", "What is InnerSource?"),
                L("Ce sont les habitudes de l'open source (code visible, contributions entre équipes, relectures) appliquées à l'intérieur d'une organisation.", "It is open source habits (visible code, contributions across teams, reviews) applied inside an organization."), 2,
                ("La publication du code d'une entreprise sous licence libre", "Publishing a company's code under an open source license"),
                ("Un hébergement de GitHub dans les locaux de l'entreprise", "Hosting GitHub on the company's premises"),
                ("Les pratiques de l'open source appliquées entre les équipes d'une organisation", "Open source practices applied between the teams of an organization"),
                ("Une licence réservée aux entreprises", "A license reserved for companies")),
            One("q6", L("À quoi sert GitHub Sponsors ?", "What is GitHub Sponsors for?"),
                L("Il permet de soutenir financièrement les personnes et les organisations qui font vivre l'open source. Le Marketplace, lui, propose des actions et des applications.", "It lets you financially support the people and organizations behind open source. The Marketplace offers actions and apps."), 3,
                ("À acheter des applications", "To buy apps"),
                ("À afficher de la publicité dans un README", "To display advertising in a README"),
                ("À recruter des contributeurs", "To recruit contributors"),
                ("À soutenir financièrement des auteurs de projets open source", "To financially support open source maintainers"))
        ]
    };

    // ─── 6. Automatiser ─────────────────────────────────────────────────────

    public static SmagxLab CertAutomate() => new()
    {
        Id = "certification-automatiser",
        Track = CertificationTrack,
        Step = 6,
        Level = LabLevel.Intermediate,
        DurationMinutes = 30,
        Title = L("Automatiser", "Automating"),
        Statement = L(
            """
            # Automatiser

            Dans `classe/calculatrice`, les tests se lancent à la main, et chacun a sa version de Python. Deux fichiers changent cela : un *workflow* GitHub Actions et un *dev container*.

            ## Votre mission

            Clonez `git@github.example:classe/calculatrice.git` et travaillez sur une branche `automatisation` :

            1. `.github/workflows/tests.yml` : un workflow déclenché par `pull_request`, dont le job tourne sur `ubuntu-latest`.
            2. `.devcontainer/devcontainer.json` : un conteneur dont l'image est `mcr.microsoft.com/devcontainers/python:3`.
            3. Publiez la branche, ouvrez une pull request et fusionnez-la.
            4. Répondez aux questions.

            Un modèle, à compléter là où il y a des points :

            ```yaml
            name: Tests
            on: ...
            jobs:
              tests:
                runs-on: ...
                steps:
                  - uses: actions/checkout@v7
                  - run: python -m unittest
            ```

            ```json
            {
              "name": "Calculatrice",
              "image": "..."
            }
            ```

            SMAG-X garde ces fichiers sans les exécuter : sur GitHub, le résultat des tests s'afficherait au bas de la pull request.
            """,
            """
            # Automating

            In `classe/calculatrice`, the tests are run by hand, and everyone has their own version of Python. Two files change that: a GitHub Actions *workflow* and a *dev container*.

            ## Your mission

            Clone `git@github.example:classe/calculatrice.git` and work on an `automatisation` branch:

            1. `.github/workflows/tests.yml`: a workflow triggered by `pull_request`, whose job runs on `ubuntu-latest`.
            2. `.devcontainer/devcontainer.json`: a container whose image is `mcr.microsoft.com/devcontainers/python:3`.
            3. Publish the branch, open a pull request and merge it.
            4. Answer the questions.

            A template, to complete where the dots are:

            ```yaml
            name: Tests
            on: ...
            jobs:
              tests:
                runs-on: ...
                steps:
                  - uses: actions/checkout@v7
                  - run: python -m unittest
            ```

            ```json
            {
              "name": "Calculatrice",
              "image": "..."
            }
            ```

            SMAG-X keeps these files without running them: on GitHub, the test results would show at the bottom of the pull request.
            """),
        Roles = [Me],
        Setup = Published("calculatrice", """
            write calcul.py def somme(a, b):\n    return a + b\n
            write test_calcul.py import unittest\nfrom calcul import somme\n\nclass TestSomme(unittest.TestCase):\n    def test_somme(self):\n        self.assertEqual(somme(2, 3), 5)\n
            """) + "@moi\n" + Connected,
        Objectives =
        [
            O("evenement", 1, L("Le workflow se déclenche sur pull_request", "The workflow is triggered by pull_request"),
                L("La clé on dit quel événement lance le workflow. L'objectif porte sur main, donc après la fusion.", "The on key says which event starts the workflow. The objective is about main, so after the merge."),
                OnForge(SmagxCheckType.ForgeFile, "calculatrice", "main", ".github/workflows/tests.yml", "pull_request")),
            O("machine", 1, L("Le job tourne sur ubuntu-latest", "The job runs on ubuntu-latest"),
                L("La clé runs-on choisit la machine (le runner).", "The runs-on key picks the machine (the runner)."),
                OnForge(SmagxCheckType.ForgeFile, "calculatrice", "main", ".github/workflows/tests.yml", "runs-on: ubuntu-latest")),
            O("conteneur", 1, L("Le dev container utilise l'image Python", "The dev container uses the Python image"),
                L("Le fichier va dans le dossier .devcontainer.", "The file goes in the .devcontainer folder."),
                OnForge(SmagxCheckType.ForgeFile, "calculatrice", "main", ".devcontainer/devcontainer.json", "mcr.microsoft.com/devcontainers/python:3")),
            O("demande", 2, L("La pull request d'automatisation est fusionnée", "The automatisation pull request is merged"),
                L("Le changement passe par une pull request, pas par un push sur main.", "The change goes through a pull request, not through a push to main."),
                new SmagxCheck { Type = SmagxCheckType.ForgePullRequest, Role = "moi", Host = GitHub, Project = "classe/calculatrice", Branch = "automatisation", State = SmagxForgeState.Merged })
        ],
        Questions =
        [
            Match("q1", L("Associez les mots de GitHub Actions à leur sens.", "Match the words of GitHub Actions with their meaning."),
                L("Un événement lance un workflow ; ses jobs tournent chacun sur un runner ; un job enchaîne des étapes (steps), dont certaines appellent une action prête à l'emploi.", "An event starts a workflow; each of its jobs runs on a runner; a job goes through steps, some of which call a ready-made action."),
                ("workflow", "workflow", "le fichier YAML qui décrit l'automatisation", "the YAML file that describes the automation"),
                ("event", "event", "ce qui déclenche l'exécution", "what triggers the run"),
                ("runner", "runner", "la machine qui exécute un job", "the machine that runs a job"),
                ("action", "action", "une brique réutilisable, appelée avec uses", "a reusable building block, called with uses")),
            One("q2", L("Dans quel dossier GitHub cherche-t-il les workflows ?", "In which folder does GitHub look for workflows?"),
                L("Un fichier YAML placé ailleurs que dans .github/workflows n'est jamais exécuté.", "A YAML file placed anywhere but in .github/workflows never runs."), 1,
                (".github/actions", ".github/actions"), (".github/workflows", ".github/workflows"), (".actions", ".actions"), ("workflows, à la racine", "workflows, at the root")),
            One("q3", L("Vous voulez corriger une faute depuis un navigateur, tout de suite, sans terminal. Que choisir ?", "You want to fix a typo from a browser, right away, without a terminal. What should you choose?"),
                L("github.dev (touche `.` dans un dépôt) ouvre un éditeur dans le navigateur, sans machine ni terminal. Un codespace démarre une machine, avec terminal et exécution.", "github.dev (press `.` in a repository) opens an editor in the browser, without a machine or a terminal. A codespace starts a machine, with a terminal and execution."), 0,
                ("github.dev", "github.dev"), ("Codespaces", "Codespaces"), ("GitHub Actions", "GitHub Actions"), ("GitHub Pages", "GitHub Pages")),
            One("q4", L("Que décrit `devcontainer.json` ?", "What does `devcontainer.json` describe?"),
                L("Image, extensions, commandes d'installation : tous les codespaces du dépôt démarrent avec le même environnement.", "Image, extensions, setup commands: every codespace of the repository starts with the same environment."), 2,
                ("Les droits d'accès au dépôt", "The access rights to the repository"),
                ("Le serveur de production", "The production server"),
                ("L'environnement de développement d'un codespace", "The development environment of a codespace"),
                ("Les déclencheurs d'un workflow", "The triggers of a workflow")),
            One("q5", L("Qu'apporte l'*agent mode* de Copilot par rapport à la complétion de code ?", "What does Copilot's agent mode add to code completion?"),
                L("À partir d'une demande, il choisit les fichiers, les modifie, lance des commandes et corrige ses erreurs. Vous gardez la relecture et la décision.", "From a request, it picks the files, edits them, runs commands and fixes its errors. Reviewing and deciding remain yours."), 3,
                ("Il propose la fin de la ligne en cours", "It suggests the end of the current line"),
                ("Il fusionne les pull requests sans relecture", "It merges pull requests without a review"),
                ("Il traduit les messages de commit", "It translates commit messages"),
                ("Il enchaîne plusieurs étapes : modifier des fichiers, lancer des commandes, se corriger", "It goes through several steps: editing files, running commands, correcting itself")),
            One("q6", L("Une entreprise veut choisir de façon centrale qui utilise Copilot et exclure des fichiers. Quelle offre au minimum ?", "A company wants to decide centrally who uses Copilot and to exclude files. Which plan, at least?"),
                L("Copilot Business apporte la gestion des licences, les règles d'organisation et l'exclusion de contenus. Enterprise y ajoute des fonctions pour les grandes organisations.", "Copilot Business brings license management, organization policies and content exclusion. Enterprise adds features for large organizations."), 1,
                ("Copilot Free", "Copilot Free"), ("Copilot Business", "Copilot Business"), ("Copilot Pro", "Copilot Pro"), ("Copilot Pro+", "Copilot Pro+"))
        ]
    };

    // ─── 7. Sécurité et administration ──────────────────────────────────────

    public static SmagxLab CertSecurity() => new()
    {
        Id = "certification-securite-et-administration",
        Track = CertificationTrack,
        Step = 7,
        Level = LabLevel.Intermediate,
        DurationMinutes = 30,
        Title = L("Sécurité et administration", "Security and administration"),
        Statement = L(
            """
            # Sécurité et administration

            Hier, un `git push` malheureux a vidé la page d'accueil de `classe/association`. Vous allez protéger `main` : plus aucun changement sans la relecture d'une autre personne.

            ## Votre mission

            1. Dans les réglages du projet, protégez `main` et demandez **1** approbation.
            2. Clonez `git@github.example:classe/association.git`, modifiez un fichier sur `main` et essayez de le pousser : lisez le refus de GitHub.
            3. Placez ce travail sur une branche `charte`, publiez-la et ouvrez une pull request. Vous ne pouvez pas l'approuver vous-même : laissez-la **ouverte**, en attente de Camille.
            4. Camille, elle, attend votre relecture : approuvez sa pull request, puis fusionnez-la.
            5. Répondez aux questions.

            SMAG-X ne simule pas les rôles : tout le monde peut régler la protection. Sur GitHub, il faut le rôle **Admin** ou un rôle personnalisé qui le permet, et la règle ne s'applique pas aux administrateurs par défaut : pour qu'ils soient refusés eux aussi, comme ici, on coche « Do not allow bypassing the above settings ».
            """,
            """
            # Security and administration

            Yesterday, an unfortunate `git push` emptied the home page of `classe/association`. You are going to protect `main`: no more changes without a review by someone else.

            ## Your mission

            1. In the project's settings, protect `main` and require **1** approval.
            2. Clone `git@github.example:classe/association.git`, change a file on `main` and try to push it: read GitHub's refusal.
            3. Put that work on a `charte` branch, publish it and open a pull request. You cannot approve it yourself: leave it **open**, waiting for Camille.
            4. Camille, in turn, is waiting for your review: approve their pull request, then merge it.
            5. Answer the questions.

            SMAG-X does not simulate roles: anyone can set the protection. On GitHub, it takes the **Admin** role or a custom role that allows it, and by default the rule does not apply to administrators: for them to be refused too, as here, "Do not allow bypassing the above settings" must be ticked.
            """),
        Roles = [Me],
        Setup = Published("association", """
            write index.html <h1>Association des élèves</h1>\n
            write charte.md # Charte\n
            """) + Camille("association") + """
            $ git switch -c double-facteur
            write SECURITY.md # Sécurité\n\nL'authentification à deux facteurs est obligatoire.\n
            $ git add SECURITY.md
            $ git commit -m "Double facteur obligatoire"
            $ git push -u origin double-facteur
            pull github.example:classe/association double-facteur main Double facteur obligatoire\nÀ relire avant la réunion.
            @moi

            """ + Connected,
        Objectives =
        [
            O("protection", 2, L("main est protégée et demande une approbation", "main is protected and requires an approval"),
                L("Carte Forge, onglet Réglages du projet.", "Forge card, Settings tab of the project."),
                new SmagxCheck { Type = SmagxCheckType.ForgeProtected, Host = GitHub, Project = "classe/association", Branch = "main", Count = 1 }),
            O("attente", 2, L("Votre pull request charte est ouverte, en attente", "Your charte pull request is open, waiting"),
                L("git switch -c charte emporte votre commit sur une nouvelle branche.", "git switch -c charte takes your commit to a new branch."),
                new SmagxCheck { Type = SmagxCheckType.ForgePullRequest, Role = "moi", Host = GitHub, Project = "classe/association", Branch = "charte", State = SmagxForgeState.Open }),
            O("relecture", 1, L("Vous avez approuvé la pull request de Camille", "You approved Camille's pull request"),
                L("Onglet Pull requests, bouton Approuver.", "Pull requests tab, Approve button."),
                new SmagxCheck { Type = SmagxCheckType.ForgeReview, Role = "moi", Host = GitHub, Project = "classe/association", Branch = "double-facteur", State = SmagxForgeState.Approved }),
            O("fusion", 1, L("La pull request de Camille est fusionnée", "Camille's pull request is merged"),
                L("La protection l'autorise dès qu'elle est approuvée.", "The protection allows it as soon as it is approved."),
                new SmagxCheck { Type = SmagxCheckType.ForgePullRequest, Host = GitHub, Project = "classe/association", Branch = "double-facteur", State = SmagxForgeState.Merged })
        ],
        Questions =
        [
            Match("q1", L("Donnez à chacun le rôle le plus faible qui suffit, sur un dépôt d'organisation.", "Give each person the lowest role that is enough, on an organization's repository."),
                L("Du plus faible au plus fort : Read, Triage, Write, Maintain, Admin. Fin 2026, GitHub a ajouté Moderate, entre Triage et Write, pour modérer les issues sans pousser de code ; l'examen peut ne citer que les cinq autres.", "From lowest to highest: Read, Triage, Write, Maintain, Admin. In late 2026, GitHub added Moderate, between Triage and Write, to moderate issues without pushing code; the exam may mention only the other five."),
                ("Trier les issues, sans pousser de code", "Triaging issues, without pushing code", "Triage", "Triage"),
                ("Pousser des branches", "Pushing branches", "Write", "Write"),
                ("Supprimer le dépôt", "Deleting the repository", "Admin", "Admin"),
                ("Lire et cloner un dépôt privé", "Reading and cloning a private repository", "Read", "Read")),
            Many("q2", L("Qu'est-ce qui renforce la connexion à votre compte GitHub ? (plusieurs réponses)", "What strengthens the sign-in to your GitHub account? (several answers)"),
                L("Une passkey, une clé de sécurité ou une application d'authentification prouvent que vous détenez un objet, en plus du mot de passe ou à sa place. Changer de nom ou masquer son adresse n'y fait rien.", "A passkey, a security key or an authenticator app proves that you hold something, on top of the password or instead of it. Changing your name or hiding your address does nothing for that."), [0, 1],
                ("Une passkey", "A passkey"),
                ("Une application d'authentification (TOTP)", "An authenticator app (TOTP)"),
                ("Un nom de compte difficile à deviner", "An account name that is hard to guess"),
                ("Une adresse électronique masquée", "A hidden email address")),
            One("q3", L("Votre téléphone est perdu, et avec lui l'application d'authentification. Que faut-il avoir gardé ?", "Your phone is lost, and the authenticator app with it. What should you have kept?"),
                L("Les recovery codes se téléchargent en activant la double authentification, ou plus tard dans les réglages ; chacun sert une fois. Sans eux ni autre moyen de récupération, l'accès au compte est perdu.", "Recovery codes are downloaded when enabling two-factor authentication, or later in the settings; each works once. Without them or another recovery method, access to the account is lost."), 2,
                ("La liste de vos dépôts", "The list of your repositories"),
                ("Une copie du dépôt", "A copy of the repository"),
                ("Les recovery codes", "The recovery codes"),
                ("L'ancien mot de passe", "The previous password")),
            Match("q4", L("Qui voit un dépôt, selon sa visibilité ?", "Who can see a repository, depending on its visibility?"),
                L("La visibilité internal n'existe que dans les organisations d'un compte enterprise : elle sert l'InnerSource.", "Internal visibility only exists in organizations owned by an enterprise account: it serves InnerSource."),
                ("public", "public", "tout le monde", "everyone"),
                ("private", "private", "les personnes à qui l'accès est donné", "the people who were given access"),
                ("internal", "internal", "les membres de l'entreprise", "the members of the enterprise")),
            Fact("q5", L("Une règle de protection peut empêcher la fusion tant que les tests (*status checks*) ne sont pas passés.", "A protection rule can prevent merging until the status checks have passed."),
                L("C'est l'option « Require status checks to pass before merging », souvent alliée aux approbations.", "That is the \"Require status checks to pass before merging\" option, often combined with approvals."), true),
            One("q6", L("Que changent les Enterprise Managed Users ?", "What do Enterprise Managed Users change?"),
                L("Les comptes sont créés et gérés par l'entreprise depuis son fournisseur d'identité ; ils ne peuvent pas publier de contenu public.", "The accounts are created and managed by the company from its identity provider; they cannot publish public content."), 1,
                ("Chacun relie son compte personnel à l'entreprise", "Everyone links their personal account to the enterprise"),
                ("L'entreprise crée et gère les comptes depuis son fournisseur d'identité", "The enterprise creates and manages the accounts from its identity provider"),
                ("Tous les dépôts deviennent publics", "Every repository becomes public"),
                ("Les mots de passe sont enregistrés dans un dépôt", "The passwords are stored in a repository"))
        ]
    };
}
