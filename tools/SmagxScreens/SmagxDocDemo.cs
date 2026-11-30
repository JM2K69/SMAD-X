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
