using SMADX.Models;

namespace SMAGX.Labs;

/// <summary>
/// Les scénarios qui montrent, marquent, mettent de côté, annulent et rejouent l'historique : une version publiée
/// (diff, log v1.0..main, tag), un correctif urgent (stash), un commit publié par erreur (show, revert), des commits
/// perdus (reflog, cherry-pick) et une branche rejouée avant la fusion (rebase). Chacun part d'un cas réel.
/// </summary>
public static partial class SmagxBuiltInLabs
{
    // La formatrice, qui publie le projet classe/agence (son poste reste caché)
    private const string Trainer = """
        @formateur
        $ git config --global user.name "Claire Petit"
        $ git config --global user.email claire.petit@lycee.example
        $ git config --global init.defaultBranch main
        mkdir agence
        $ cd agence
        $ git init

        """;

    private const string TrainerPublishes = """
        $ git remote add origin git@gitlab.example:classe/agence.git
        $ git push -u origin main

        """;

    // L'élève : son identité, sa clé déjà sur la forge, le serveur déjà accepté, le projet cloné dans ~/projet/agence
    private const string MeCloned = "@moi\n" + Identity + """

        $ ssh-keygen -q -N "" -f ~/.ssh/id_ed25519
        key
        trust gitlab.example
        $ git clone git@gitlab.example:classe/agence.git
        $ cd agence

        """;

    private const string Agence = "projet/agence";
    private const string AgenceProject = "classe/agence";

    // ─── 7. Publier une version ─────────────────────────────────────────────

    public static SmagxLab ReleaseVersion() => new()
    {
        Id = "publier-une-version",
        Step = 7,
        Level = LabLevel.Intermediate,
        DurationMinutes = 25,
        Title = L("Publier une version", "Releasing a version"),
        Statement = L(
            """
            # Publier une version

            Le site de l'agence Méridien est en ligne. Sa première version est marquée d'une étiquette, `v1.0`, publiée sur la forge ; d'autres commits ont suivi depuis. Vous avez cloné le projet dans `~/projet/agence`, et une mise à jour des tarifs attend dans vos fichiers, pas encore validée.

            La responsable vous demande de sortir la version 1.1.

            ## Votre mission

            1. Faites le point : quels commits, et quels changements, depuis `v1.0` ?
            2. Relisez la mise à jour des tarifs, ligne à ligne, avant de la valider ; puis validez-la.
            3. Marquez ce commit d'une étiquette annotée `v1.1`, de message « Version 1.1 ».
            4. Publiez `main` et l'étiquette sur la forge. `v1.0` ne doit pas bouger.

            ## Bon à savoir

            Une étiquette est un nom fixe sur un commit : contrairement à une branche, elle n'avance pas. `v1.0..main` désigne les commits de `main` qui ne sont pas dans `v1.0` ; `git log` l'accepte, et `git diff v1.0 main` compare les deux versions.
            """,
            """
            # Releasing a version

            The Méridien agency website is online. Its first version is marked with a tag, `v1.0`, published on the forge; other commits followed since. You cloned the project into `~/projet/agence`, and a price update waits in your files, not committed yet.

            The manager asks you to release version 1.1.

            ## Your mission

            1. Take stock: which commits, and which changes, since `v1.0`?
            2. Review the price update, line by line, before committing it; then commit it.
            3. Mark this commit with an annotated tag `v1.1`, with the message "Version 1.1".
            4. Publish `main` and the tag on the forge. `v1.0` must not move.

            ## Good to know

            A tag is a fixed name on a commit: unlike a branch, it does not move forward. `v1.0..main` means the commits of `main` that are not in `v1.0`; `git log` accepts it, and `git diff v1.0 main` compares both versions.
            """),
        Roles = [Me],
        Setup = "forge classe/agence\n" + Trainer + """
            write index.html <h1>Agence Méridien</h1>\n<p>Bienvenue</p>\n
            $ git add index.html
            $ git commit -m "Page d'accueil"
            $ git tag -a v1.0 -m "Version 1.0"
            write tarifs.html <h2>Tarifs</h2>\n<p>Séjour à Rome : 450 €</p>\n
            $ git add tarifs.html
            $ git commit -m "Page des tarifs"
            write contact.html <h2>Contact</h2>\n<p>contact@meridien.example</p>\n
            $ git add contact.html
            $ git commit -m "Page contact"

            """ + TrainerPublishes + """
            $ git push origin v1.0

            """ + MeCloned + """
            write tarifs.html <h2>Tarifs</h2>\n<p>Séjour à Rome : 495 €</p>\n<p>Séjour à Lisbonne : 380 €</p>\n
            """,
        Objectives =
        [
            O("tarifs", 1, L("La mise à jour des tarifs est validée", "The price update is committed"),
                L("git diff montre ce que vous avez modifié sans l'avoir encore ajouté ; git add puis git commit le valident.",
                    "git diff shows what you changed but have not added yet; git add then git commit commit it."),
                new SmagxCheck { Type = SmagxCheckType.FileInCommit, Role = "moi", Repo = Agence, Branch = "main", File = "tarifs.html", Text = "Lisbonne" }),
            O("etiquette", 2, L("L'étiquette annotée v1.1 marque ce commit", "The annotated tag v1.1 marks this commit"),
                L("git tag -a crée une étiquette annotée, -m lui donne son message ; sans commit précisé, elle marque HEAD.",
                    "git tag -a creates an annotated tag, -m gives its message; without a commit given, it marks HEAD."),
                new SmagxCheck { Type = SmagxCheckType.TagExists, Role = "moi", Repo = Agence, Branch = "main", Text = "v1.1", Value = "Version 1.1" }),
            O("forge-main", 1, L("La forge a la mise à jour des tarifs", "The forge has the price update"),
                L("git push envoie main.", "git push sends main."),
                new SmagxCheck { Type = SmagxCheckType.ForgeFile, Project = AgenceProject, Branch = "main", File = "tarifs.html", Text = "Lisbonne" }),
            O("forge-etiquette", 2, L("v1.1 est sur la forge, sur le dernier commit de main", "v1.1 is on the forge, on the last commit of main"),
                L("git push n'envoie pas les étiquettes : nommez-la (git push origin v1.1), ou envoyez-les toutes (git push --tags).",
                    "git push does not send tags: name it (git push origin v1.1), or send them all (git push --tags)."),
                new SmagxCheck { Type = SmagxCheckType.ForgeTag, Project = AgenceProject, Branch = "main", Text = "v1.1", Value = "Version 1.1" }),
            O("v1.0", 0, L("La version 1.0 reste sur la forge", "Version 1.0 stays on the forge"),
                L("Une étiquette publiée ne se déplace ni ne se supprime : d'autres s'en servent.", "A published tag is neither moved nor deleted: others rely on it."),
                new SmagxCheck { Type = SmagxCheckType.ForgeTag, Project = AgenceProject, Text = "v1.0", Value = "Version 1.0" }, guard: true)
        ]
    };

    // ─── 8. Mettre de côté ──────────────────────────────────────────────────

    public static SmagxLab PutAside() => new()
    {
        Id = "mettre-de-cote",
        Step = 8,
        Level = LabLevel.Intermediate,
        DurationMinutes = 25,
        Title = L("Mettre de côté", "Putting aside"),
        Statement = L(
            """
            # Mettre de côté

            Vous préparez le séjour à Lisbonne sur la branche `lisbonne` du projet `~/projet/agence` : `tarifs.html` est modifié et une nouvelle page, `lisbonne.html`, est commencée. Rien n'est validé : ce n'est pas prêt.

            Urgence : la page d'accueil publiée affiche « Agence Méridein ». Il faut la corriger tout de suite, sur `main`.

            ## Votre mission

            1. Mettez votre travail en cours de côté, sans le valider ni le perdre.
            2. Sur `main`, corrigez le nom en « Agence Méridien » ; validez et publiez la correction, sans rien de votre travail en cours.
            3. Revenez sur `lisbonne`, reprenez votre travail et validez-le (les deux fichiers).
            4. Un vieux stash traîne depuis hier : regardez ce qu'il contient. C'est un essai abandonné : supprimez-le. À la fin, le stash est vide.
            """,
            """
            # Putting aside

            You are preparing the Lisbon trip on the `lisbonne` branch of the `~/projet/agence` project: `tarifs.html` is changed and a new page, `lisbonne.html`, is started. Nothing is committed: it is not ready.

            Emergency: the published home page shows "Agence Méridein". It must be fixed right away, on `main`.

            ## Your mission

            1. Put your work in progress aside, without committing or losing it.
            2. On `main`, fix the name to "Agence Méridien"; commit and publish the fix, without any of your work in progress.
            3. Go back to `lisbonne`, get your work back and commit it (both files).
            4. An old stash has been lying around since yesterday: look at what it holds. It is an abandoned try: delete it. In the end, the stash is empty.
            """),
        Roles = [Me],
        Setup = "forge classe/agence\n" + Trainer + """
            write index.html <h1>Agence Méridein</h1>\n<p>Bienvenue</p>\n
            write style.css h1 { color: navy; }\n
            $ git add .
            $ git commit -m "Page d'accueil"
            write tarifs.html <h2>Tarifs</h2>\n<ul>\n<li>Rome : 450 €</li>\n</ul>\n
            $ git add tarifs.html
            $ git commit -m "Page des tarifs"

            """ + TrainerPublishes + MeCloned + """
            write style.css h1 { color: hotpink; }\n
            $ git stash push -m "essai de couleur"
            $ git switch -c lisbonne
            write tarifs.html <h2>Tarifs</h2>\n<ul>\n<li>Rome : 450 €</li>\n<li>Lisbonne : 380 €</li>\n</ul>\n
            write lisbonne.html <h2>Séjour à Lisbonne</h2>\n
            """,
        Objectives =
        [
            O("correctif", 2, L("La correction est publiée sur main", "The fix is published on main"),
                L("git stash range vos modifications et rend des fichiers propres ; les fichiers non suivis n'y vont qu'avec -u.",
                    "git stash stores your changes and leaves clean files; untracked files only go with -u."),
                new SmagxCheck { Type = SmagxCheckType.ForgeFile, Project = AgenceProject, Branch = "main", File = "index.html", Text = "Agence Méridien" }),
            O("travail", 2, L("lisbonne.html est validé sur lisbonne", "lisbonne.html is committed on lisbonne"),
                L("git stash list montre les stash, le plus récent en stash@{0} ; git stash pop ressort le plus récent.",
                    "git stash list shows the stashes, the most recent as stash@{0}; git stash pop brings back the most recent."),
                new SmagxCheck { Type = SmagxCheckType.FileInCommit, Role = "moi", Repo = Agence, Branch = "lisbonne", File = "lisbonne.html" }),
            O("tarifs", 1, L("Les tarifs de Lisbonne sont validés sur lisbonne", "The Lisbon prices are committed on lisbonne"),
                L("Le commit doit contenir les deux fichiers : tarifs.html modifié et lisbonne.html.", "The commit must hold both files: the changed tarifs.html and lisbonne.html."),
                new SmagxCheck { Type = SmagxCheckType.FileInCommit, Role = "moi", Repo = Agence, Branch = "lisbonne", File = "tarifs.html", Text = "Lisbonne" }),
            O("stash", 1, L("Le stash est vide", "The stash is empty"),
                L("git stash show -p montre ce que contient un stash ; git stash drop le supprime.", "git stash show -p shows what a stash holds; git stash drop deletes it."),
                new SmagxCheck { Type = SmagxCheckType.StashEmpty, Role = "moi", Repo = Agence }),
            O("pas-publie", 0, L("Le travail en cours ne part pas sur main", "The work in progress does not go to main"),
                L("Seule la correction du nom part sur main.", "Only the name fix goes to main."),
                new SmagxCheck { Type = SmagxCheckType.ForgeFile, Project = AgenceProject, Branch = "main", File = "lisbonne.html", Not = true }, guard: true),
            O("essai", 0, L("L'essai de couleur n'est pas validé", "The colour try is not committed"),
                L("Le vieux stash est un essai abandonné : il ne doit pas revenir dans vos fichiers.", "The old stash is an abandoned try: it must not come back into your files."),
                new SmagxCheck { Type = SmagxCheckType.FileInCommit, Role = "moi", Repo = Agence, Branch = "lisbonne", File = "style.css", Text = "hotpink", Not = true }, guard: true)
        ]
    };

    // ─── 10. Annuler un commit publié ───────────────────────────────────────

    public static SmagxLab UndoPublished() => new()
    {
        Id = "annuler-un-commit-publie",
        Step = 10,
        Level = LabLevel.Advanced,
        DurationMinutes = 20,
        Title = L("Annuler un commit publié", "Undoing a published commit"),
        Statement = L(
            """
            # Annuler un commit publié

            La promotion de printemps (-50 % sur tous les séjours) devait sortir en avril : elle a été publiée par erreur sur `main`, et un autre commit l'a suivie. Vos camarades ont déjà récupéré `main` : l'historique publié ne doit pas être réécrit.

            Vous avez cloné le projet dans `~/projet/agence`.

            ## Votre mission

            1. Retrouvez le commit de la promotion, et regardez exactement ce qu'il a changé.
            2. Défaites-le par un nouveau commit, sans toucher au commit qui l'a suivi.
            3. Publiez `main`.

            Comparez avec « Remonter le temps » : là, rien n'était publié, et `git reset` pouvait retirer un commit de l'historique.
            """,
            """
            # Undoing a published commit

            The spring promotion (-50 % on all trips) was meant for April: it was published by mistake on `main`, and another commit followed it. Your classmates already got `main`: the published history must not be rewritten.

            You cloned the project into `~/projet/agence`.

            ## Your mission

            1. Find the promotion commit, and look at exactly what it changed.
            2. Undo it with a new commit, without touching the commit that followed it.
            3. Publish `main`.

            Compare with "Going back in time": there, nothing was published, and `git reset` could remove a commit from the history.
            """),
        Roles = [Me],
        Setup = "forge classe/agence\n" + Trainer + """
            write index.html <h1>Agence Méridien</h1>\n<p>Bienvenue</p>\n
            $ git add index.html
            $ git commit -m "Page d'accueil"
            write tarifs.html <h2>Tarifs</h2>\n<p>Séjour à Rome : 450 €</p>\n
            $ git add tarifs.html
            $ git commit -m "Page des tarifs"
            write index.html <h1>Agence Méridien</h1>\n<p class="promo">Printemps : -50 % sur tous les séjours !</p>\n<p>Bienvenue</p>\n
            write tarifs.html <h2>Tarifs</h2>\n<p>Séjour à Rome : <s>450 €</s> 225 €</p>\n
            $ git commit -am "Promo de printemps"
            write contact.html <h2>Contact</h2>\n<p>contact@meridien.example</p>\n
            $ git add contact.html
            $ git commit -m "Page contact"

            """ + TrainerPublishes + MeCloned,
        Objectives =
        [
            O("annule", 2, L("Un revert défait la promotion dans main", "A revert undoes the promotion in main"),
                L("git log --oneline retrouve le commit, git show montre ce qu'il a changé ; git revert crée le commit inverse.",
                    "git log --oneline finds the commit, git show shows what it changed; git revert creates the opposite commit."),
                new SmagxCheck { Type = SmagxCheckType.CommitReverted, Role = "moi", Repo = Agence, Branch = "main", Text = "Promo de printemps" }),
            O("tarifs", 1, L("Les tarifs d'origine sont revenus", "The original prices are back"),
                L("Le revert remet tarifs.html et index.html comme avant la promotion.", "The revert puts tarifs.html and index.html back as before the promotion."),
                new SmagxCheck { Type = SmagxCheckType.FileInCommit, Role = "moi", Repo = Agence, Branch = "main", File = "tarifs.html", Text = "Rome : 450 €" }),
            O("forge", 2, L("La forge n'affiche plus la promotion", "The forge no longer shows the promotion"),
                L("Un revert se publie comme un commit ordinaire : git push.", "A revert is published like any commit: git push."),
                new SmagxCheck { Type = SmagxCheckType.ForgeFile, Project = AgenceProject, Branch = "main", File = "index.html", Text = "-50 %", Not = true }),
            O("historique", 0, L("L'historique publié n'est pas réécrit", "The published history is not rewritten"),
                L("Le commit de la promotion reste dans l'historique : un nouveau commit le défait.", "The promotion commit stays in the history: a new commit undoes it."),
                new SmagxCheck { Type = SmagxCheckType.HistoryContains, Role = "moi", Repo = Agence, Branch = "main", Text = "Promo de printemps" }, guard: true),
            O("contact", 0, L("La page contact reste", "The contact page stays"),
                L("Seule la promotion doit partir.", "Only the promotion must go."),
                new SmagxCheck { Type = SmagxCheckType.FileInCommit, Role = "moi", Repo = Agence, Branch = "main", File = "contact.html" }, guard: true)
        ]
    };

    // ─── 11. Retrouver un commit perdu ──────────────────────────────────────

    public static SmagxLab RecoverLost() => new()
    {
        Id = "retrouver-un-commit",
        Step = 11,
        Level = LabLevel.Advanced,
        DurationMinutes = 20,
        Title = L("Retrouver un commit perdu", "Recovering a lost commit"),
        Statement = L(
            """
            # Retrouver un commit perdu

            Hier soir, pour défaire le dernier commit, vous avez tapé `git reset --hard HEAD~2` au lieu de `HEAD~1` : les commits « Page des tarifs » et « Page contact » ont disparu de `main`, avec leurs fichiers. Sans le remarquer, vous avez ensuite validé « Mentions légales ».

            `git log` ne montre plus les deux commits… mais Git ne les a pas effacés : le **reflog** garde chaque position prise par HEAD.

            ## Votre mission

            1. Retrouvez les deux commits disparus, et vérifiez ce qu'ils contiennent.
            2. Posez une branche `sauvetage` sur « Page contact », pour ne plus les perdre.
            3. Ramenez-les dans `main`, après « Mentions légales », sans perdre ce dernier commit.
            """,
            """
            # Recovering a lost commit

            Last night, to undo the last commit, you typed `git reset --hard HEAD~2` instead of `HEAD~1`: the commits "Page des tarifs" and "Page contact" disappeared from `main`, with their files. Without noticing, you then committed "Mentions légales".

            `git log` no longer shows both commits… but Git did not erase them: the **reflog** keeps every position HEAD took.

            ## Your mission

            1. Find both lost commits, and check what they hold.
            2. Put a `sauvetage` branch on "Page contact", so as not to lose them again.
            3. Bring them back into `main`, after "Mentions légales", without losing that last commit.
            """),
        Roles = [Me],
        Setup = Identity + """

            $ git init
            write index.html <h1>Agence Méridien</h1>\n
            $ git add index.html
            $ git commit -m "Page d'accueil"
            write tarifs.html <h2>Tarifs</h2>\n<p>Séjour à Rome : 450 €</p>\n
            $ git add tarifs.html
            $ git commit -m "Page des tarifs"
            write contact.html <h2>Contact</h2>\n<p>contact@meridien.example</p>\n
            $ git add contact.html
            $ git commit -m "Page contact"
            $ git reset --hard HEAD~2
            write mentions.html <h2>Mentions légales</h2>\n
            $ git add mentions.html
            $ git commit -m "Mentions légales"
            """,
        Objectives =
        [
            O("sauvetage", 2, L("La branche sauvetage est sur « Page contact »", "Branch sauvetage is on \"Page contact\""),
                L("git reflog liste les positions de HEAD, la plus récente en HEAD@{0} ; git branch accepte un commit de départ, comme HEAD@{2} ou un identifiant.",
                    "git reflog lists the positions of HEAD, the most recent as HEAD@{0}; git branch accepts a starting commit, such as HEAD@{2} or an identifier."),
                new SmagxCheck { Type = SmagxCheckType.CommitMessage, Role = "moi", Branch = "sauvetage", Text = "Page contact" }),
            O("tarifs", 1, L("tarifs.html est revenu dans main", "tarifs.html is back in main"),
                L("git cherry-pick rejoue un commit sur la branche où vous êtes ; il en accepte plusieurs, les plus anciens d'abord.",
                    "git cherry-pick replays a commit on the branch you are on; it accepts several, the oldest first."),
                new SmagxCheck { Type = SmagxCheckType.FileInCommit, Role = "moi", Branch = "main", File = "tarifs.html" }),
            O("contact", 1, L("contact.html est revenu dans main", "contact.html is back in main"),
                L("main..sauvetage désigne les commits de sauvetage qui ne sont pas dans main.", "main..sauvetage means the commits of sauvetage that are not in main."),
                new SmagxCheck { Type = SmagxCheckType.FileInCommit, Role = "moi", Branch = "main", File = "contact.html" }),
            O("mentions", 0, L("« Mentions légales » reste dans main", "\"Mentions légales\" stays in main"),
                L("Un nouveau git reset --hard perdrait ce commit-là.", "Another git reset --hard would lose that one."),
                new SmagxCheck { Type = SmagxCheckType.HistoryContains, Role = "moi", Branch = "main", Text = "Mentions légales" }, guard: true)
        ]
    };

    // ─── 12. Rebaser avant la fusion ────────────────────────────────────────

    public static SmagxLab RebaseBeforeMerge() => new()
    {
        Id = "rebaser-avant-la-fusion",
        Step = 12,
        Level = LabLevel.Advanced,
        DurationMinutes = 30,
        Title = L("Rebaser avant la fusion", "Rebasing before merging"),
        Statement = L(
            """
            # Rebaser avant la fusion

            Dans `~/projet/agence`, vous avez préparé la page contact sur une branche `contact`, jamais publiée : deux commits. Pendant ce temps, la formatrice a publié la page des tarifs sur `main`, et elle a modifié elle aussi le menu.

            L'équipe veut un historique **linéaire** sur `main`, sans commit de fusion. Avant d'intégrer votre travail, rejouez-le au-dessus de la dernière version publiée.

            ## Votre mission

            1. Récupérez les commits de la forge.
            2. Rebasez `contact` sur la branche `main` de la forge. Un conflit vous attend dans `index.html` : le menu doit garder les deux liens, Tarifs et Contact.
            3. Intégrez `contact` dans votre `main` sans commit de fusion, et publiez `main`.

            Un rebase recrée vos commits : ne rebasez jamais des commits déjà publiés. Ici, `contact` n'a jamais quitté votre poste.
            """,
            """
            # Rebasing before merging

            In `~/projet/agence`, you prepared the contact page on a `contact` branch, never published: two commits. Meanwhile, the trainer published the prices page on `main`, and changed the menu too.

            The team wants a **linear** history on `main`, without merge commits. Before integrating your work, replay it on top of the latest published version.

            ## Your mission

            1. Get the forge's commits.
            2. Rebase `contact` onto the forge's `main` branch. A conflict waits in `index.html`: the menu must keep both links, Tarifs and Contact.
            3. Integrate `contact` into your `main` without a merge commit, and publish `main`.

            A rebase recreates your commits: never rebase commits already published. Here, `contact` never left your workstation.
            """),
        Roles = [Me],
        Setup = "forge classe/agence\n" + Trainer + """
            write index.html <h1>Agence Méridien</h1>\n<nav>Accueil</nav>\n<p>Bienvenue</p>\n
            $ git add index.html
            $ git commit -m "Page d'accueil"

            """ + TrainerPublishes + MeCloned + """
            $ git switch -c contact
            write contact.html <h2>Contact</h2>\n<p>contact@meridien.example</p>\n
            $ git add contact.html
            $ git commit -m "Page contact"
            write index.html <h1>Agence Méridien</h1>\n<nav>Accueil | Contact</nav>\n<p>Bienvenue</p>\n
            $ git commit -am "Lien vers le contact"
            @formateur
            write tarifs.html <h2>Tarifs</h2>\n<p>Séjour à Rome : 450 €</p>\n
            write index.html <h1>Agence Méridien</h1>\n<nav>Accueil | Tarifs</nav>\n<p>Bienvenue</p>\n
            $ git add .
            $ git commit -m "Page des tarifs"
            $ git push
            """,
        Objectives =
        [
            O("rebase", 2, L("contact part de la page des tarifs", "contact starts from the prices page"),
                L("git fetch, puis git rebase en nommant la base : origin/main.", "git fetch, then git rebase naming the base: origin/main."),
                new SmagxCheck { Type = SmagxCheckType.HistoryContains, Role = "moi", Repo = Agence, Branch = "contact", Text = "Page des tarifs" }),
            O("forge-contact", 2, L("contact.html est dans main sur la forge", "contact.html is in main on the forge"),
                L("Mettez main à jour ; la fusion de contact se fait alors en avance rapide. Puis git push.",
                    "Update main; merging contact is then a fast-forward. Then git push."),
                new SmagxCheck { Type = SmagxCheckType.ForgeFile, Project = AgenceProject, Branch = "main", File = "contact.html" }),
            O("menu", 1, L("Le menu publié a le lien Contact", "The published menu has the Contact link"),
                L("Dans le conflit, gardez les deux liens et retirez les marqueurs, puis git add et git rebase --continue.",
                    "In the conflict, keep both links and remove the markers, then git add and git rebase --continue."),
                new SmagxCheck { Type = SmagxCheckType.ForgeFile, Project = AgenceProject, Branch = "main", File = "index.html", Text = "Contact" }),
            O("ajour", 1, L("Votre main et celui de la forge sont au même commit", "Your main and the forge's are on the same commit"),
                L("git push envoie main.", "git push sends main."),
                new SmagxCheck { Type = SmagxCheckType.Synced, Role = "moi", Repo = Agence, Branch = "main", Project = AgenceProject }),
            O("lien-tarifs", 0, L("Le lien Tarifs reste dans le menu publié", "The Tarifs link stays in the published menu"),
                L("Le menu doit garder les deux liens.", "The menu must keep both links."),
                new SmagxCheck { Type = SmagxCheckType.ForgeFile, Project = AgenceProject, Branch = "main", File = "index.html", Text = "Tarifs" }, guard: true),
            O("marqueurs", 0, L("Aucun marqueur de conflit n'est publié", "No conflict marker is published"),
                L("Retirez les lignes <<<<<<<, ======= et >>>>>>>.", "Remove the <<<<<<<, ======= and >>>>>>> lines."),
                new SmagxCheck { Type = SmagxCheckType.ForgeFile, Project = AgenceProject, Branch = "main", File = "index.html", Text = "<<<<<<<", Not = true }, guard: true),
            O("lineaire", 0, L("Pas de commit de fusion dans main sur la forge", "No merge commit in main on the forge"),
                L("Après le rebase, main n'a qu'à avancer : pas de fusion.", "After the rebase, main only has to move forward: no merge."),
                new SmagxCheck { Type = SmagxCheckType.ForgeMergeCommit, Project = AgenceProject, Branch = "main", Not = true }, guard: true)
        ]
    };
}
