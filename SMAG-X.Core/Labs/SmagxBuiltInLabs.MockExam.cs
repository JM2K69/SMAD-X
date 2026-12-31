using SMADX.Models;

namespace SMAGX.Labs;

/// <summary>
/// La huitième étape du parcours de certification : un examen blanc de 40 questions, réparties sur les sept domaines du
/// programme de GitHub Foundations selon leur poids. Une seule vérification, puis le résultat par domaine et les explications.
/// </summary>
public static partial class SmagxBuiltInLabs
{
    private static readonly (string Fr, string En)[] Domains =
    [
        ("Git et GitHub, les bases", "Git and GitHub basics"),
        ("Travailler dans les dépôts", "Working with repositories"),
        ("Collaborer", "Collaboration features"),
        ("Développement moderne", "Modern development"),
        ("Gérer un projet", "Project management"),
        ("Confidentialité, sécurité, administration", "Privacy, security, administration"),
        ("Communauté GitHub", "GitHub community")
    ];

    /// <summary>Les questions d'un domaine (à partir de 1), chacune sur un point : l'examen compte des questions, pas des parts.</summary>
    private static IEnumerable<LabQuestion> Domain(int number, params LabQuestion[] questions)
    {
        foreach (var question in questions)
        {
            question.Topic = L(Domains[number - 1].Fr, Domains[number - 1].En);
            question.Points = 1;
            question.Partial = false;
        }
        return questions;
    }

    public static SmagxLab CertMockExam() => new()
    {
        Id = "certification-examen-blanc",
        Track = CertificationTrack,
        Step = 8,
        Level = LabLevel.Advanced,
        DurationMinutes = 100,
        QuestionChecks = 1,
        Title = L("Examen blanc", "Mock exam"),
        Statement = L(
            """
            # Examen blanc

            Quarante questions en cent minutes, la durée de l'examen **GitHub Foundations**. Elles suivent les sept domaines du programme officiel, selon leur poids.

            - Répondez à tout : une question laissée vide compte zéro.
            - **Une seule vérification** : elle fige vos réponses, donne votre résultat par domaine et explique chaque question.
            - Une question à plusieurs réponses n'est juste que si toutes le sont.
            - Le temps est mesuré, il ne vous arrête pas.

            GitHub donne la réussite à 700 sur un barème de 1000, sans publier le nombre de bonnes réponses que cela représente. Ici, visez **80 %**, et aucun domaine sous la moitié.

            Ces questions sont écrites pour SMAG-X : ce ne sont pas celles de l'examen. Celui-ci n'existe pas en français : on le passe en général en anglais, et l'on peut demander 30 minutes de plus. Le bouton **English**, dans l'en-tête, vous entraîne dans les conditions réelles.
            """,
            """
            # Mock exam

            Forty questions in one hundred minutes, the length of the **GitHub Foundations** exam. They follow the seven domains of the official syllabus, according to their weight.

            - Answer everything: a question left empty scores zero.
            - **A single check**: it locks your answers, gives your result per domain and explains each question.
            - A question with several answers is only right if all of them are.
            - Time is measured, it does not stop you.

            GitHub sets the pass mark at 700 on a scale of 1000, without publishing how many right answers that is. Here, aim for **80%**, with no domain below half.

            These questions were written for SMAG-X: they are not the exam's.
            """),
        Roles = [Me],
        Setup = "@moi\n" + Identity,
        Questions =
        [
            // ─── 1. Git et GitHub, les bases : 11 questions ───
            .. Domain(1,
                One("q1", L("Vous modifiez un fichier suivi par Git. Que faut-il faire pour qu'il entre dans le prochain commit ?", "You change a file tracked by Git. What must you do for it to be part of the next commit?"),
                    L("Le commit prend ce qui est dans l'index (staging area), et git add l'y met.", "A commit takes what is in the staging area, and git add puts it there."), 1,
                    ("L'enregistrer suffit", "Saving it is enough"), ("L'ajouter à l'index avec git add", "Add it to the staging area with git add"),
                    ("Le pousser avec git push", "Push it with git push"), ("Le renommer", "Rename it")),
                One("q2", L("Quelle commande crée une copie locale complète d'un dépôt hébergé sur GitHub ?", "Which command creates a full local copy of a repository hosted on GitHub?"),
                    L("git clone télécharge les fichiers et tout l'historique, et règle le dépôt distant origin.", "git clone downloads the files and the whole history, and sets up the origin remote."), 2,
                    ("git init", "git init"), ("git fetch", "git fetch"), ("git clone", "git clone"), ("git branch", "git branch")),
                One("q3", L("Que contient un commit ?", "What does a commit contain?"),
                    L("Un commit est un instantané, relié à son parent, avec un auteur, une date et un message.", "A commit is a snapshot, linked to its parent, with an author, a date and a message."), 0,
                    ("Un instantané du projet, un auteur, une date, un message et un lien vers son parent", "A snapshot of the project, an author, a date, a message and a link to its parent"),
                    ("Seulement le nom des fichiers modifiés", "Only the names of the changed files"),
                    ("Une copie du dépôt distant", "A copy of the remote repository"),
                    ("La liste des issues ouvertes", "The list of open issues")),
                Fact("q4", L("Créer une branche recopie tous les fichiers du projet dans un nouveau dossier.", "Creating a branch copies all the project's files into a new folder."),
                    L("Une branche n'est qu'un nom qui désigne un commit : la créer est immédiat.", "A branch is only a name that points at a commit: creating one is immediate."), false),
                Many("q5", L("Qu'est-ce que GitHub ajoute à Git ? (deux réponses)", "What does GitHub add to Git? (two answers)"),
                    L("Les pull requests et les issues sont des fonctions de GitHub. Les commits et les branches viennent de Git.", "Pull requests and issues are GitHub features. Commits and branches come from Git."), [1, 2],
                    ("Les commits", "Commits"), ("Les pull requests", "Pull requests"), ("Les issues", "Issues"), ("Les branches", "Branches")),
                One("q6", L("Dans GitHub Flow, quand ouvre-t-on la pull request ?", "In GitHub Flow, when is the pull request opened?"),
                    L("Elle s'ouvre dès que la branche a des commits à montrer ; la relecture se fait dedans, et la fusion vient après.", "It is opened as soon as the branch has commits to show; the review happens in it, and the merge comes after."), 3,
                    ("Avant de créer la branche", "Before creating the branch"), ("Après la fusion dans main", "After merging into main"),
                    ("Une fois la branche supprimée", "Once the branch is deleted"), ("Après avoir poussé des commits sur la branche, avant la fusion", "After pushing commits to the branch, before merging")),
                One("q7", L("Comment écrire du code sur plusieurs lignes dans un commentaire GitHub ?", "How do you write code over several lines in a GitHub comment?"),
                    L("Trois accents graves ouvrent et ferment le bloc ; le nom du langage, après les premiers, colore le code.", "Three backticks open and close the block; the language name after the first ones highlights the code."), 1,
                    ("Entre deux étoiles", "Between two asterisks"), ("Entre deux lignes de trois accents graves", "Between two lines of three backticks"),
                    ("Après un croisillon", "After a hash"), ("Entre crochets", "Between square brackets")),
                One("q8", L("Quelqu'un débute et ne veut pas du terminal, mais veut gérer des commits sur son poste. Que lui conseiller ?", "Someone is starting out and does not want a terminal, but wants to manage commits on their computer. What do you recommend?"),
                    L("GitHub Desktop est l'application graphique pour les commits, les branches et les push depuis le poste.", "GitHub Desktop is the graphical app for commits, branches and pushes from the computer."), 0,
                    ("GitHub Desktop", "GitHub Desktop"), ("GitHub Mobile", "GitHub Mobile"), ("GitHub Pages", "GitHub Pages"), ("GitHub Sponsors", "GitHub Sponsors")),
                One("q9", L("À quoi GitHub Mobile est-il le plus utile ?", "What is GitHub Mobile most useful for?"),
                    L("Sur téléphone, on lit ses notifications, on répond, on relit et on fusionne. Pour développer, il faut un éditeur.", "On a phone, you read notifications, reply, review and merge. To develop, you need an editor."), 2,
                    ("Compiler un projet", "Building a project"), ("Héberger un site", "Hosting a site"),
                    ("Traiter ses notifications et relire une pull request en déplacement", "Handling notifications and reviewing a pull request on the move"), ("Créer un dev container", "Creating a dev container")),
                One("q10", L("Une entreprise doit garder son code sur ses propres serveurs. Quelle offre choisir ?", "A company must keep its code on its own servers. Which product should it choose?"),
                    L("GitHub Enterprise Server s'installe chez soi ; Enterprise Cloud est hébergé par GitHub.", "GitHub Enterprise Server is self-hosted; Enterprise Cloud is hosted by GitHub."), 3,
                    ("GitHub Free", "GitHub Free"), ("GitHub Team", "GitHub Team"), ("GitHub Enterprise Cloud", "GitHub Enterprise Cloud"), ("GitHub Enterprise Server", "GitHub Enterprise Server")),
                One("q11", L("Quelle commande montre les fichiers modifiés, ceux de l'index et ceux que Git ne suit pas ?", "Which command shows the changed files, the staged ones and the untracked ones?"),
                    L("git status décrit l'état courant ; git log montre l'historique des commits.", "git status describes the current state; git log shows the commit history."), 0,
                    ("git status", "git status"), ("git log", "git log"), ("git remote", "git remote"), ("git show", "git show"))),

            // ─── 2. Travailler dans les dépôts : 5 questions ───
            .. Domain(2,
                One("q12", L("Quel fichier GitHub affiche-t-il sur la page d'accueil d'un dépôt ?", "Which file does GitHub display on a repository's home page?"),
                    L("Le README présente le projet : à quoi il sert, comment l'installer et l'utiliser.", "The README introduces the project: what it is for, how to install and use it."), 2,
                    ("LICENSE", "LICENSE"), ("CODEOWNERS", "CODEOWNERS"), ("README.md", "README.md"), (".gitignore", ".gitignore")),
                One("q13", L("Où placer CODEOWNERS pour que GitHub en tienne compte ?", "Where should CODEOWNERS go for GitHub to take it into account?"),
                    L("GitHub le cherche dans .github, à la racine puis dans docs, sur la branche visée par la pull request.", "GitHub looks for it in .github, at the root, then in docs, on the branch the pull request targets."), 1,
                    ("Dans n'importe quel dossier", "In any folder"), ("Dans .github, à la racine ou dans docs", "In .github, at the root or in docs"),
                    ("Dans les réglages du compte", "In the account settings"), ("Dans .git", "In .git")),
                One("q14", L("Quelle est la différence entre mettre une étoile (Star) et suivre (Watch) un dépôt ?", "What is the difference between starring and watching a repository?"),
                    L("L'étoile sert de marque-page et de remerciement ; Watch abonne aux notifications.", "A star is a bookmark and a thank you; Watch subscribes you to notifications."), 3,
                    ("Aucune", "None"), ("L'étoile donne le droit d'écrire", "A star gives write access"),
                    ("Watch crée une copie du dépôt", "Watch creates a copy of the repository"), ("L'étoile sert de marque-page, Watch envoie des notifications", "A star is a bookmark, Watch sends notifications")),
                One("q15", L("Vous voulez que toute nouvelle issue précise la version et les étapes pour reproduire la panne. Que mettre en place ?", "You want every new issue to state the version and the steps to reproduce the fault. What do you set up?"),
                    L("Les modèles d'issues, dans .github/ISSUE_TEMPLATE, préremplissent la description ou présentent un formulaire.", "Issue templates, in .github/ISSUE_TEMPLATE, prefill the description or present a form."), 0,
                    ("Un modèle d'issue (issue template)", "An issue template"), ("Un jalon", "A milestone"), ("Un fichier LICENSE", "A LICENSE file"), ("Une règle de protection", "A protection rule")),
                One("q16", L("Où essayer une nouveauté de l'interface de GitHub avant sa sortie pour tous ?", "Where can you try a new GitHub interface feature before it is released to everyone?"),
                    L("Feature preview, dans le menu de votre photo de profil, active ou désactive les nouveautés proposées à l'essai.", "Feature preview, in your profile picture menu, turns the features on trial on or off."), 2,
                    ("Dans l'onglet Insights du dépôt", "In the repository's Insights tab"), ("Dans le Marketplace", "In the Marketplace"),
                    ("Dans Feature preview, menu du profil", "In Feature preview, in the profile menu"), ("Dans GitHub Pages", "In GitHub Pages"))),

            // ─── 3. Collaborer : 6 questions ───
            .. Domain(3,
                One("q17", L("La description d'une pull request vers `main`, branche par défaut, contient « Closes #42 ». Que se passe-t-il ?", "The description of a pull request to `main`, the default branch, contains \"Closes #42\". What happens?"),
                    L("Le mot-clé relie les deux dès l'ouverture, et l'issue se ferme à la fusion.", "The keyword links the two as soon as it is opened, and the issue closes on merge."), 1,
                    ("L'issue 42 se ferme à l'ouverture de la pull request", "Issue 42 closes when the pull request is opened"),
                    ("L'issue 42 se ferme à la fusion", "Issue 42 closes when it is merged"),
                    ("La pull request 42 est annulée", "Pull request 42 is cancelled"),
                    ("Rien : il faut fermer l'issue à la main", "Nothing: the issue must be closed by hand")),
                One("q18", L("Dans une discussion de la catégorie Q&A, que peut faire la personne qui a posé la question ?", "In a discussion of the Q&A category, what can the person who asked do?"),
                    L("Marquer une réponse la met en avant : les suivants trouvent la solution sans tout lire.", "Marking an answer highlights it: the next readers find the solution without reading everything."), 0,
                    ("Marquer un commentaire comme réponse", "Mark a comment as the answer"), ("Fusionner la discussion dans main", "Merge the discussion into main"),
                    ("Lancer un workflow", "Run a workflow"), ("Supprimer les commentaires des autres", "Delete other people's comments")),
                One("q19", L("Vous voulez n'afficher que les issues ouvertes qui vous sont assignées, étiquetées bug. Quel filtre ?", "You want to show only the open issues assigned to you and labelled bug. Which filter?"),
                    L("Les qualificatifs se combinent : is pour l'état, assignee pour la personne (@me, c'est vous), label pour l'étiquette.", "Qualifiers combine: is for the state, assignee for the person (@me is you), label for the label."), 3,
                    ("bug @me", "bug @me"), ("author:@me bug:open", "author:@me bug:open"), ("is:closed label:bug", "is:closed label:bug"), ("is:issue is:open assignee:@me label:bug", "is:issue is:open assignee:@me label:bug")),
                One("q20", L("Vous voulez partager un extrait de configuration, sans créer de projet. Que choisir ?", "You want to share a snippet of configuration without creating a project. What do you choose?"),
                    L("Un gist partage un ou quelques fichiers. C'est un petit dépôt Git : on peut le cloner et le dupliquer.", "A gist shares one or a few files. It is a small Git repository: it can be cloned and forked."), 2,
                    ("Un wiki", "A wiki"), ("Une release", "A release"), ("Un gist", "A gist"), ("Un jalon", "A milestone")),
                Fact("q21", L("L'auteur d'une pull request peut l'approuver.", "The author of a pull request can approve it."),
                    L("GitHub refuse l'approbation de son propre travail : c'est le sens d'une relecture.", "GitHub refuses the approval of one's own work: that is the point of a review."), false),
                One("q22", L("Pourquoi recevez-vous des notifications d'une issue d'un dépôt que vous ne suivez pas ?", "Why do you get notifications from an issue in a repository you do not watch?"),
                    L("Être mentionné, assigné ou commenter abonne à la conversation ; Unsubscribe y met fin.", "Being mentioned, being assigned or commenting subscribes you to the conversation; Unsubscribe ends it."), 1,
                    ("Vous avez mis une étoile au dépôt", "You starred the repository"), ("On vous y a mentionné, ou vous l'avez commentée", "You were mentioned in it, or you commented on it"),
                    ("Le dépôt est public", "The repository is public"), ("Vous avez cloné le dépôt", "You cloned the repository"))),

            // ─── 4. Développement moderne : 5 questions ───
            .. Domain(4,
                One("q23", L("Un workflow doit lancer les tests à chaque pull request. Quelle clé le précise ?", "A workflow must run the tests on every pull request. Which key says so?"),
                    L("on liste les événements ; runs-on choisit la machine ; steps, les étapes d'un job.", "on lists the events; runs-on picks the machine; steps, the steps of a job."), 0,
                    ("on", "on"), ("runs-on", "runs-on"), ("steps", "steps"), ("needs", "needs")),
                One("q24", L("Dans un workflow, deux jobs n'ont pas de lien entre eux. Comment s'exécutent-ils ?", "In a workflow, two jobs are not linked to each other. How do they run?"),
                    L("Les jobs tournent en parallèle par défaut ; needs fait attendre l'un après l'autre.", "Jobs run in parallel by default; needs makes one wait for the other."), 2,
                    ("L'un après l'autre, par ordre alphabétique", "One after the other, in alphabetical order"), ("Seul le premier s'exécute", "Only the first one runs"),
                    ("En parallèle", "In parallel"), ("Sur la même machine, dans le même dossier", "On the same machine, in the same folder")),
                One("q25", L("Vous devez exécuter et déboguer une application depuis une tablette, avec un terminal. Que choisir ?", "You must run and debug an application from a tablet, with a terminal. What do you choose?"),
                    L("Un codespace est une machine dans le nuage, avec terminal, exécution et ports. github.dev n'est qu'un éditeur.", "A codespace is a machine in the cloud, with a terminal, execution and ports. github.dev is only an editor."), 3,
                    ("github.dev", "github.dev"), ("GitHub Mobile", "GitHub Mobile"), ("Un gist", "A gist"), ("GitHub Codespaces", "GitHub Codespaces")),
                One("q26", L("Vous assignez une issue à l'agent de Copilot sur GitHub. Qu'obtenez-vous ?", "You assign an issue to the Copilot agent on GitHub. What do you get?"),
                    L("L'agent travaille en arrière-plan sur une branche, puis ouvre une pull request que vous relisez.", "The agent works in the background on a branch, then opens a pull request for you to review."), 1,
                    ("Un commit direct sur main", "A commit straight to main"), ("Une pull request à relire", "A pull request to review"),
                    ("Une réponse par courriel", "An answer by email"), ("Une issue fermée sans changement", "An issue closed without changes")),
                One("q27", L("Dans Copilot Chat, pourquoi changer de modèle ?", "In Copilot Chat, why switch models?"),
                    L("Les modèles n'ont pas les mêmes forces : certains répondent vite, d'autres raisonnent mieux sur un problème difficile. Dans tous les cas, on relit la réponse.", "Models have different strengths: some answer quickly, others reason better on a hard problem. In every case, you review the answer."), 0,
                    ("Pour en choisir un adapté à la tâche, plus rapide ou meilleur en raisonnement", "To pick one suited to the task, faster or better at reasoning"),
                    ("Pour changer la langue de l'interface", "To change the interface language"),
                    ("Pour donner accès au dépôt à une autre personne", "To give another person access to the repository"),
                    ("Pour ne plus avoir à relire le code", "So as not to review the code any more"))),

            // ─── 5. Gérer un projet : 4 questions ───
            .. Domain(5,
                One("q28", L("Un projet (GitHub Projects) réunit des issues de trois dépôts. Est-ce possible ?", "A project (GitHub Projects) gathers issues from three repositories. Is that possible?"),
                    L("Un projet appartient à une personne ou à une organisation : il réunit des issues, des pull requests et des brouillons (draft items) de plusieurs dépôts.", "A project belongs to a person or an organization: it gathers issues, pull requests and draft items from several repositories."), 1,
                    ("Non, un projet appartient à un seul dépôt", "No, a project belongs to a single repository"), ("Oui, un projet peut réunir plusieurs dépôts", "Yes, a project can span several repositories"),
                    ("Oui, si les dépôts sont des forks", "Yes, if the repositories are forks"), ("Non, il faut un jalon par dépôt", "No, one milestone per repository is needed")),
                One("q29", L("Qu'affiche un jalon (milestone) ?", "What does a milestone show?"),
                    L("Un jalon a une échéance et un pourcentage : la part de ses issues et pull requests déjà fermées.", "A milestone has a due date and a percentage: the share of its issues and pull requests already closed."), 3,
                    ("Le temps passé par personne", "The time spent per person"), ("Les tests en échec", "The failing tests"),
                    ("Les visites du dépôt", "The repository's visits"), ("L'avancement vers une échéance", "The progress towards a due date")),
                One("q30", L("Dans un projet, comment ajouter une information « Priorité » avec les valeurs Haute, Moyenne, Basse ?", "In a project, how do you add a \"Priority\" field with the values High, Medium, Low?"),
                    L("Un champ personnalisé à choix unique convient ; il existe aussi des champs texte, nombre, date et itération.", "A single select custom field fits; there are also text, number, date and iteration fields."), 0,
                    ("Un champ personnalisé à choix unique", "A single select custom field"), ("Une branche par priorité", "One branch per priority"),
                    ("Un fichier PRIORITY.md", "A PRIORITY.md file"), ("Un workflow GitHub Actions", "A GitHub Actions workflow")),
                One("q31", L("Que donne la partie Insights d'un projet ?", "What does the Insights part of a project give?"),
                    L("Elle trace des graphiques à partir des éléments du projet : par statut, par personne, au fil du temps.", "It draws charts from the project's items: by status, by person, over time."), 2,
                    ("Les failles des dépendances", "The vulnerabilities of the dependencies"), ("Les réponses enregistrées", "The saved replies"),
                    ("Des graphiques sur les éléments du projet", "Charts about the project's items"), ("Le code le plus modifié", "The most modified code"))),

            // ─── 6. Confidentialité, sécurité, administration : 5 questions ───
            .. Domain(6,
                One("q32", L("Une bénévole doit gérer les issues et les pull requests, sans pousser de code. Quel rôle sur le dépôt ?", "A volunteer must manage issues and pull requests, without pushing code. Which role on the repository?"),
                    L("Triage permet d'étiqueter, d'assigner et de fermer. Write ajoute le droit de pousser.", "Triage allows labelling, assigning and closing. Write adds the right to push."), 1,
                    ("Read", "Read"), ("Triage", "Triage"), ("Write", "Write"), ("Maintain", "Maintain")),
                One("q33", L("Qu'est-ce qu'une passkey ?", "What is a passkey?"),
                    L("Une passkey est une clé cryptographique gardée par votre appareil ou votre gestionnaire de mots de passe, débloquée par empreinte, visage ou code ; elle tient lieu de mot de passe et de second facteur, et résiste à l'hameçonnage.", "A passkey is a cryptographic key kept by your device or password manager, unlocked by fingerprint, face or PIN; it stands for both the password and the second factor, and resists phishing."), 0,
                    ("Une clé gardée par votre appareil, qui remplace le mot de passe", "A key kept by your device, which replaces the password"),
                    ("Un mot de passe partagé par l'équipe", "A password shared by the team"),
                    ("Un code envoyé par SMS", "A code sent by text message"),
                    ("Une clé publique placée dans le dépôt", "A public key placed in the repository")),
                Many("q34", L("Que peut exiger une règle de protection de branche avant la fusion ? (deux réponses)", "What can a branch protection rule require before merging? (two answers)"),
                    L("Approbations, tests réussis, conversations résolues, commits signés : la règle porte sur la façon de fusionner, pas sur l'offre ou le nombre d'étoiles.", "Approvals, passing checks, resolved conversations, signed commits: the rule is about how merging happens, not about the plan or the number of stars."), [0, 3],
                    ("Des approbations", "Approvals"), ("Un nombre d'étoiles", "A number of stars"), ("Un abonnement Copilot", "A Copilot subscription"), ("Des tests (status checks) réussis", "Passing status checks")),
                One("q35", L("Comment donner accès à douze dépôts à chaque personne qui rejoint le support ?", "How do you give every person who joins the support group access to twelve repositories?"),
                    L("Une équipe reçoit les droits une fois ; en faire partie suffit ensuite.", "A team receives the access once; being a member is then enough."), 2,
                    ("En partageant un compte", "By sharing an account"), ("En rendant les dépôts publics", "By making the repositories public"),
                    ("En créant une équipe (team) qui a accès aux dépôts", "By creating a team that has access to the repositories"), ("En nommant chacun Owner de l'organisation", "By making everyone an Owner of the organization")),
                One("q36", L("Qui peut voir un dépôt de visibilité internal ?", "Who can see a repository with internal visibility?"),
                    L("Internal ouvre le dépôt en lecture à toute l'entreprise, sans le rendre public.", "Internal opens the repository for reading to the whole enterprise, without making it public."), 3,
                    ("Tout internaute", "Anyone on the internet"), ("Seulement son créateur", "Only its creator"),
                    ("Les comptes qui ont la double authentification", "Accounts with two-factor authentication"), ("Les membres de l'entreprise", "The members of the enterprise"))),

            // ─── 7. Communauté GitHub : 4 questions ───
            .. Domain(7,
                One("q37", L("Que trouve-t-on dans le GitHub Marketplace ?", "What do you find in the GitHub Marketplace?"),
                    L("Le Marketplace réunit des actions pour les workflows et des applications qui se branchent sur GitHub.", "The Marketplace gathers actions for workflows and apps that plug into GitHub."), 1,
                    ("Des offres d'emploi", "Job offers"), ("Des actions et des applications", "Actions and apps"), ("Des ordinateurs", "Computers"), ("Des noms de domaine", "Domain names")),
                One("q38", L("Que se passe-t-il quand vous suivez (Follow) une personne ?", "What happens when you follow a person?"),
                    L("Son activité publique apparaît dans votre fil d'accueil. Suivre ne donne aucun droit.", "Their public activity appears in your home feed. Following gives no access."), 0,
                    ("Son activité publique apparaît sur votre page d'accueil", "Their public activity appears on your home page"),
                    ("Vous obtenez l'accès à ses dépôts privés", "You get access to their private repositories"),
                    ("Vos commits lui sont attribués", "Your commits are attributed to them"),
                    ("Vos dépôts lui sont transférés", "Your repositories are transferred to them")),
                One("q39", L("Quel est l'avantage de l'open source pour une équipe ?", "What is a benefit of open source for a team?"),
                    L("Le code visible reçoit des relectures, des corrections et des idées de l'extérieur. Cela demande de l'entretien et une licence claire.", "Visible code receives reviews, fixes and ideas from outside. It takes maintenance and a clear license."), 2,
                    ("Le code n'a plus besoin de licence", "The code no longer needs a license"), ("Les failles disparaissent d'elles-mêmes", "Vulnerabilities disappear by themselves"),
                    ("Des personnes extérieures relisent, corrigent et améliorent le code", "People from outside review, fix and improve the code"), ("Plus personne n'a à entretenir le projet", "Nobody has to maintain the project any more")),
                One("q40", L("Votre dépôt public reste introuvable. Que faire pour qu'on le découvre par son sujet ?", "Your public repository is hard to find. What helps people discover it by subject?"),
                    L("Les topics classent le dépôt par sujet dans la recherche et dans Explore ; une description et un README clairs font le reste.", "Topics sort the repository by subject in search and in Explore; a clear description and README do the rest."), 3,
                    ("Le renommer chaque semaine", "Rename it every week"), ("Le passer en internal", "Make it internal"),
                    ("Ouvrir des issues vides", "Open empty issues"), ("Lui ajouter des topics et une description", "Add topics and a description to it")))
        ]
    };
}
