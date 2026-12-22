using System.Linq;
using SMADX.Models;
using SMARX.Models;
using SMARX.Samples;
using static SMARX.Models.NtfsAce;

namespace SMARX.Labs
{
    /// <summary>
    /// Quatre exercices courts, une notion chacun : l'umask, le sticky bit, le masque d'une ACL POSIX, l'héritage NTFS.
    /// Chacun a un piège, tenu par une garde : l'ouvrir à tous, ou régler autre chose que ce qui est demandé, ne passe pas.
    /// </summary>
    public static partial class SmarxBuiltInLabs
    {
        private static LabChoice Choice(string id, LocalizedText text, bool correct = false) => new() { Id = id, Text = text, Correct = correct };

        private static LabQuestion Question(string id, LocalizedText title, LocalizedText hint, params LabChoice[] choices) =>
            new() { Id = id, Points = 1, Kind = LabQuestionKind.SingleChoice, Title = title, Hint = hint, Choices = [.. choices] };

        private static LocalizedText None => new();

        private static SmarxObjective AccountsUnchanged(string id, SmarxSystem system, string account = "*") => account == "*"
            ? Objective(id, 0, L("Les comptes ne changent pas", "The accounts do not change"), None,
                new SmarxCheck { Type = SmarxCheckType.AccountUnchanged, System = system, Account = account }, guard: true)
            : Objective(id, 0, L($"Le compte {account} ne change pas", $"The account {account} does not change"), None,
                new SmarxCheck { Type = SmarxCheckType.AccountUnchanged, System = system, Account = account }, guard: true);

        // ─── Linux : l'umask ─────────────────────────────────────────────────────

        public const string Workshop = "/srv/atelier";

        public static SmarxLab LinuxUmask()
        {
            var host = LinuxSamples.FileServer();
            host.User("bob")!.Umask = "077";
            host.Find("/srv")!.Children.Add(LinuxNode.Directory("atelier", "root", "projet", "2775",
                LinuxNode.File("lisez-moi.txt", "root", "projet", "0644")));
            return new SmarxLab
            {
                Id = "linux-umask",
                Level = LabLevel.Beginner,
                DurationMinutes = 20,
                Title = L("Les droits des fichiers à venir", "The permissions of files to come"),
                Statement = L(
                    """
                    # Les droits des fichiers à venir

                    alice et bob (groupe **projet**) déposent leurs fichiers dans `/srv/atelier`. Le dossier est bien réglé : tout ce qu'on y crée appartient au groupe projet, et les autres comptes peuvent le lister. Il ne doit **pas changer**.

                    Ce sont les fichiers créés qui posent problème : bob ne peut pas modifier ceux d'alice, alice ne peut pas lire ceux de bob, et carol lit ce qui ne la regarde pas.

                    ## Le besoin

                    | Fichiers créés par | alice | bob | carol et dave |
                    |---|---|---|---|
                    | **alice** | les modifie | les modifie | rien |
                    | **bob** | les lit, sans les modifier | les modifie | rien |

                    Seul l'**umask** d'alice et celui de bob se règlent, dans la carte **Comptes**. La carte **Ce que recevrait un nouvel élément** montre le résultat pour le compte choisi dans le testeur.
                    """,
                    """
                    # The permissions of files to come

                    alice and bob (**projet** group) drop their files in `/srv/atelier`. The folder is set up properly: everything created in it belongs to the projet group, and the other accounts can list it. It must **not change**.

                    The created files are the problem: bob cannot modify alice's, alice cannot read bob's, and carol reads what is none of her business.

                    ## The need

                    | Files created by | alice | bob | carol and dave |
                    |---|---|---|---|
                    | **alice** | modifies them | modifies them | nothing |
                    | **bob** | reads them, without modifying them | modifies them | nothing |

                    Only the **umask** of alice and that of bob are to be set, in the **Accounts** card. The **What a new item would get** card shows the result for the account picked in the tester.
                    """),
                Start = new SmarxDocument { Linux = [host] },
                Objectives =
                [
                    New("o1", 2, "alice", "bob", "Write", true, L("bob modifie les fichiers qu'alice créera", "bob modifies the files alice will create"),
                        L("L'umask retire des droits : quel chiffre retire w au groupe aujourd'hui ?", "The umask removes permissions: which digit removes w from the group today?")),
                    New("o2", 2, "alice", "carol", "Read", false, L("carol ne lit pas les fichiers qu'alice créera", "carol does not read the files alice will create"),
                        L("carol n'est ni alice ni du groupe projet : c'est le troisième chiffre qui compte pour elle.", "carol is neither alice nor in the projet group: the third digit is the one that counts for her.")),
                    New("o3", 2, "bob", "alice", "Read", true, L("alice lit les fichiers que bob créera", "alice reads the files bob will create"),
                        L("bob garde aujourd'hui tout pour lui.", "Today bob keeps everything to himself.")),
                    New("g1", 0, "bob", "alice", "Write", false, L("alice ne modifie pas les fichiers que bob créera", "alice does not modify the files bob will create"), None, true),
                    New("g2", 0, "bob", "carol", "Read", false, L("carol ne lit pas les fichiers que bob créera", "carol does not read the files bob will create"), None, true),
                    Objective("g3", 0, L("Le dossier /srv/atelier ne change pas", "The /srv/atelier folder does not change"), None,
                        new SmarxCheck { Type = SmarxCheckType.PathUnchanged, System = SmarxSystem.Linux, Path = Workshop }, guard: true),
                    AccountsUnchanged("g4", SmarxSystem.Linux, "carol")
                ],
                Questions =
                [
                    Question("q1", L("Avec l'umask 027, quels droits reçoit un fichier créé par un éditeur de texte ?", "With umask 027, which permissions does a file created by a text editor get?"),
                        L("Un programme demande 666 pour un fichier.", "A program asks for 666 for a file."),
                        Choice("a", L("640 (rw-r-----)", "640 (rw-r-----)"), true),
                        Choice("b", L("750 (rwxr-x---)", "750 (rwxr-x---)")),
                        Choice("c", L("027 (----w-rwx)", "027 (----w-rwx)"))),
                    Question("q2", L("Un dossier a une ACL par défaut. Que devient l'umask pour les fichiers qu'on y crée ?", "A folder has a default ACL. What happens to the umask for files created in it?"),
                        L("Essayez dans /srv/projets, qui en a une.", "Try in /srv/projets, which has one."),
                        Choice("a", L("Il s'ajoute à l'ACL par défaut", "It adds to the default ACL")),
                        Choice("b", L("Il ne compte plus : l'ACL par défaut décide", "It no longer counts: the default ACL decides"), true),
                        Choice("c", L("Il remplace l'ACL par défaut", "It replaces the default ACL"))),
                    Question("q3", L("alice change son umask. Que deviennent les fichiers qu'elle a déjà créés ?", "alice changes her umask. What happens to the files she has already created?"),
                        None,
                        Choice("a", L("Ils reçoivent les nouveaux droits", "They get the new permissions")),
                        Choice("b", L("Rien : l'umask ne sert qu'à la création", "Nothing: the umask only matters at creation time"), true))
                ]
            };

            SmarxObjective New(string id, int points, string creator, string other, string operation, bool allowed, LocalizedText title, LocalizedText hint, bool guard = false) =>
                Objective(id, points, title, hint, new SmarxCheck
                {
                    Type = allowed ? SmarxCheckType.CreatedAllows : SmarxCheckType.CreatedDenies, System = SmarxSystem.Linux,
                    Account = creator, Other = other, Operation = operation, Path = Workshop
                }, guard);
        }

        // ─── Linux : le sticky bit ───────────────────────────────────────────────

        public const string DropFolder = "/srv/depot";

        public static SmarxLab LinuxStickyFolder()
        {
            const string AliceFile = DropFolder + "/devis-alice.odt";
            const string BobFile = DropFolder + "/planning-bob.ods";
            var host = LinuxSamples.FileServer();
            host.Find("/srv")!.Children.Add(LinuxNode.Directory("depot", "root", "root", "0777",
                LinuxNode.File("devis-alice.odt", "alice", "alice", "0644"),
                LinuxNode.File("planning-bob.ods", "bob", "bob", "0644")));
            return new SmarxLab
            {
                Id = "linux-depot-commun",
                Level = LabLevel.Beginner,
                DurationMinutes = 20,
                Title = L("Le dépôt où les fichiers disparaissent", "The drop folder where files vanish"),
                Statement = L(
                    """
                    # Le dépôt où les fichiers disparaissent

                    alice et bob (groupe **projet**) échangent des fichiers dans `/srv/depot`. Ce matin, un devis d'alice a disparu : quelqu'un l'a supprimé par erreur. Pourtant, `devis-alice.odt` n'est modifiable que par alice.

                    ## Le besoin

                    - alice et bob listent le dépôt, y créent des fichiers, et lisent ceux de l'autre ;
                    - chacun ne supprime **que ses propres fichiers** ;
                    - carol et dave n'entrent pas dans le dépôt ;
                    - ni les comptes ni les deux fichiers ne changent : tout se règle sur le dossier.
                    """,
                    """
                    # The drop folder where files vanish

                    alice and bob (**projet** group) exchange files in `/srv/depot`. This morning one of alice's quotes vanished: somebody deleted it by mistake. Yet only alice can modify `devis-alice.odt`.

                    ## The need

                    - alice and bob list the drop folder, create files in it, and read each other's files;
                    - each of them deletes **only their own files**;
                    - carol and dave do not get into the drop folder;
                    - neither the accounts nor the two files change: everything is set on the folder.
                    """),
                Start = new SmarxDocument { Linux = [host] },
                Objectives =
                [
                    Access("o1", 2, "bob", "Delete", AliceFile, false, L("bob ne supprime pas le fichier d'alice", "bob does not delete alice's file"),
                        L("Supprimer un fichier modifie le dossier, pas le fichier. Regardez comment est réglé /tmp.", "Deleting a file modifies the folder, not the file. Look at how /tmp is set up.")),
                    Access("o2", 2, "alice", "Delete", BobFile, false, L("alice ne supprime pas le fichier de bob", "alice does not delete bob's file"),
                        L("Le même réglage protège les deux.", "The same setting protects both.")),
                    Objective("o3", 2, L("carol et dave n'ont aucun accès", "carol and dave have no access"),
                        L("Le dossier appartient au groupe root : quel groupe doit-il avoir pour fermer la porte aux autres ?", "The folder belongs to the root group: which group should it have to shut the others out?"),
                        new SmarxCheck
                        {
                            Type = SmarxCheckType.ExactAccess, System = SmarxSystem.Linux, Accounts = ["carol", "dave"], Paths = [DropFolder, AliceFile, BobFile],
                            Operations = ["List", "Enter", "Create", "Read", "Delete"], Needs = []
                        }),
                    Access("g1", 0, "alice", "Create", DropFolder, true, L("alice crée des fichiers dans le dépôt", "alice creates files in the drop folder"), None, true),
                    Access("g2", 0, "bob", "Create", DropFolder, true, L("bob crée des fichiers dans le dépôt", "bob creates files in the drop folder"), None, true),
                    Access("g3", 0, "alice", "Delete", AliceFile, true, L("alice supprime son propre fichier", "alice deletes her own file"), None, true),
                    Access("g4", 0, "alice", "Read", BobFile, true, L("alice lit le fichier de bob", "alice reads bob's file"), None, true),
                    Access("g5", 0, "bob", "Read", AliceFile, true, L("bob lit le fichier d'alice", "bob reads alice's file"), None, true),
                    Access("g6", 0, "bob", "List", DropFolder, true, L("bob liste le dépôt", "bob lists the drop folder"), None, true),
                    Unchanged("g7", AliceFile), Unchanged("g8", BobFile),
                    AccountsUnchanged("g9", SmarxSystem.Linux)
                ],
                Questions =
                [
                    Question("q1", L("devis-alice.odt est en rw-r--r--, à alice. Pourquoi bob pouvait-il le supprimer ?", "devis-alice.odt is rw-r--r--, owned by alice. Why could bob delete it?"),
                        L("Où sont écrits les noms des fichiers ?", "Where are file names written?"),
                        Choice("a", L("Supprimer un fichier, c'est écrire dans son dossier : w et x sur le dossier suffisent", "Deleting a file means writing to its folder: w and x on the folder are enough"), true),
                        Choice("b", L("r sur un fichier permet de le supprimer", "r on a file allows deleting it")),
                        Choice("c", L("bob est dans le même groupe qu'alice", "bob is in the same group as alice"))),
                    Question("q2", L("Dans un dossier avec le sticky bit, qui peut supprimer un fichier ?", "In a folder with the sticky bit, who can delete a file?"),
                        None,
                        Choice("a", L("Le propriétaire du fichier seulement", "The file's owner only")),
                        Choice("b", L("Le propriétaire du fichier, celui du dossier, et root", "The file's owner, the folder's owner, and root"), true),
                        Choice("c", L("Tous ceux qui ont w sur le fichier", "Everyone who has w on the file"))),
                    Question("q3", L("ls -ld affiche drwxrwx--T. Que veut dire le T majuscule ?", "ls -ld shows drwxrwx--T. What does the capital T mean?"),
                        L("Comparez avec drwxrwxrwt, celui de /tmp.", "Compare with drwxrwxrwt, that of /tmp."),
                        Choice("a", L("Le sticky bit est posé, et les autres n'ont pas x", "The sticky bit is set, and others do not have x"), true),
                        Choice("b", L("Le sticky bit n'a pas pu être posé", "The sticky bit could not be set")),
                        Choice("c", L("Le dossier est temporaire", "The folder is temporary")))
                ]
            };

            SmarxObjective Unchanged(string id, string path) => Objective(id, 0, L($"{path} ne change pas", $"{path} does not change"), None,
                new SmarxCheck { Type = SmarxCheckType.PathUnchanged, System = SmarxSystem.Linux, Path = path }, guard: true);
        }

        private static SmarxObjective Access(string id, int points, string account, string operation, string path, bool allowed, LocalizedText title, LocalizedText hint,
                                             bool guard = false, SmarxSystem system = SmarxSystem.Linux) =>
            Objective(id, points, title, hint, new SmarxCheck
            {
                Type = allowed ? SmarxCheckType.AccessAllowed : SmarxCheckType.AccessDenied, System = system, Account = account, Operation = operation, Path = path
            }, guard);

        // ─── Linux : le masque d'une ACL ─────────────────────────────────────────

        public const string ClosingFolder = "/srv/cloture";

        public static SmarxLab LinuxAclMask()
        {
            const string Closing = ClosingFolder + "/cloture.ods";
            const string Report = ClosingFolder + "/bilan.ods";
            var host = LinuxSamples.FileServer();
            // Un « chmod 640 » et un « chmod 600 » sont passés par là : le masque a baissé, les entrées sont restées
            var closing = LinuxNode.File("cloture.ods", "alice", "compta", "0640");
            closing.Acl = new PosixAcl { Users = [AclEntry.Of("carol", "rw-")], GroupObj = "rw-" };
            var report = LinuxNode.File("bilan.ods", "alice", "alice", "0600");
            report.Acl = new PosixAcl { Users = [AclEntry.Of("carol", "r--")], GroupObj = "---", Groups = [AclEntry.Of("compta", "r--")] };
            var folder = LinuxNode.Directory("cloture", "root", "compta", "0750", closing, report);
            folder.Acl = new PosixAcl { Users = [AclEntry.Of("carol", "r-x")], GroupObj = "r-x" };
            host.Find("/srv")!.Children.Add(folder);
            return new SmarxLab
            {
                Id = "linux-masque-acl",
                Level = LabLevel.Intermediate,
                DurationMinutes = 25,
                Title = L("L'ACL qui ne donne plus rien", "The ACL that no longer grants anything"),
                Statement = L(
                    """
                    # L'ACL qui ne donne plus rien

                    alice prépare la clôture des comptes dans `/srv/cloture`. Elle avait donné des droits par des ACL, et tout marchait. Hier, pour « remettre les droits au propre », quelqu'un a lancé `chmod 640` sur `cloture.ods` et `chmod 600` sur `bilan.ods`. Depuis, carol et bob se plaignent, alors que leurs entrées sont toujours dans les ACL.

                    ## Le besoin

                    - carol lit et modifie `cloture.ods` ;
                    - bob (groupe **compta**) lit `cloture.ods`, **sans pouvoir le modifier** ;
                    - bob et carol lisent `bilan.ods`, sans le modifier ;
                    - alice garde ses deux fichiers, dave n'a accès à rien ;
                    - ni le dossier `/srv/cloture` ni les comptes ne changent.

                    Dans l'éditeur, comparez pour chaque entrée le droit écrit et le droit **effectif**.
                    """,
                    """
                    # The ACL that no longer grants anything

                    alice prepares the year-end closing in `/srv/cloture`. She had granted permissions through ACLs, and everything worked. Yesterday, to "clean up the permissions", somebody ran `chmod 640` on `cloture.ods` and `chmod 600` on `bilan.ods`. Since then carol and bob complain, although their entries are still in the ACLs.

                    ## The need

                    - carol reads and modifies `cloture.ods`;
                    - bob (**compta** group) reads `cloture.ods`, **without being able to modify it**;
                    - bob and carol read `bilan.ods`, without modifying it;
                    - alice keeps her two files, dave gets access to nothing;
                    - neither the `/srv/cloture` folder nor the accounts change.

                    In the editor, compare the written permission and the **effective** one for each entry.
                    """),
                Start = new SmarxDocument { Linux = [host] },
                Objectives =
                [
                    Access("o1", 3, "carol", "Write", Closing, true, L("carol modifie cloture.ods", "carol modifies cloture.ods"),
                        L("Son entrée dit rw-, mais une autre ligne de l'ACL la limite.", "Her entry says rw-, but another line of the ACL limits it.")),
                    Access("o2", 2, "bob", "Read", Report, true, L("bob lit bilan.ods", "bob reads bilan.ods"),
                        L("Avec une ACL, chmod 600 n'a pas changé les droits du groupe : il a changé le masque.", "With an ACL, chmod 600 did not change the group's permissions: it changed the mask.")),
                    Access("o3", 1, "carol", "Read", Report, true, L("carol lit bilan.ods", "carol reads bilan.ods"),
                        L("Le même masque limite toutes les entrées nommées.", "The same mask limits every named entry.")),
                    Access("g1", 0, "bob", "Write", Closing, false, L("bob ne modifie pas cloture.ods", "bob does not modify cloture.ods"), None, true),
                    Access("g2", 0, "bob", "Write", Report, false, L("bob ne modifie pas bilan.ods", "bob does not modify bilan.ods"), None, true),
                    Access("g3", 0, "carol", "Write", Report, false, L("carol ne modifie pas bilan.ods", "carol does not modify bilan.ods"), None, true),
                    Access("g4", 0, "bob", "Read", Closing, true, L("bob lit cloture.ods", "bob reads cloture.ods"), None, true),
                    Access("g5", 0, "alice", "ChangePermissions", Closing, true, L("cloture.ods reste à alice", "cloture.ods still belongs to alice"), None, true),
                    Access("g6", 0, "alice", "ChangePermissions", Report, true, L("bilan.ods reste à alice", "bilan.ods still belongs to alice"), None, true),
                    Objective("g7", 0, L("Rien n'est modifiable par les autres", "Nothing is writable by others"), None,
                        new SmarxCheck { Type = SmarxCheckType.Hygiene, System = SmarxSystem.Linux, Rule = SmarxHygieneRule.NoWorldWritable, Path = ClosingFolder }, guard: true),
                    Objective("g8", 0, L("Le dossier /srv/cloture ne change pas", "The /srv/cloture folder does not change"), None,
                        new SmarxCheck { Type = SmarxCheckType.PathUnchanged, System = SmarxSystem.Linux, Path = ClosingFolder }, guard: true),
                    AccountsUnchanged("g9", SmarxSystem.Linux)
                ],
                Questions =
                [
                    Question("q1", L("Un fichier a une ACL. Que change chmod g=r sur ce fichier ?", "A file has an ACL. What does chmod g=r change on that file?"),
                        L("ls -l montre la même chose à la place des droits du groupe.", "ls -l shows the same thing in place of the group's permissions."),
                        Choice("a", L("Les droits du groupe propriétaire", "The owning group's permissions")),
                        Choice("b", L("Le masque de l'ACL", "The ACL's mask"), true),
                        Choice("c", L("Toutes les entrées de l'ACL", "Every entry of the ACL"))),
                    Question("q2", L("Quelles entrées le masque ne limite-t-il pas ?", "Which entries does the mask not limit?"),
                        None,
                        Choice("a", L("Le propriétaire et les autres", "The owner and others"), true),
                        Choice("b", L("Les utilisateurs nommés", "Named users")),
                        Choice("c", L("Le groupe propriétaire", "The owning group"))),
                    Question("q3", L("getfacl affiche « user:carol:rw-  #effective:r-- ». Que peut faire carol ?", "getfacl shows “user:carol:rw-  #effective:r--”. What can carol do?"),
                        None,
                        Choice("a", L("Lire et modifier", "Read and modify")),
                        Choice("b", L("Lire seulement", "Read only"), true),
                        Choice("c", L("Rien", "Nothing")))
                ]
            };
        }

        // ─── Windows : casser l'héritage proprement ──────────────────────────────

        public const string PayrollFolder = @"D:\Partages\Compta\Paie";

        public static SmarxLab WindowsBrokenInheritance()
        {
            const string Bonuses = PayrollFolder + @"\primes.xlsx";
            const string LastYear = PayrollFolder + @"\primes-2025.xlsx";
            const string Parent = @"D:\Partages\Compta";
            const string Admins = WellKnown.Administrators;
            var windows = SmarxSystem.Windows;
            var host = WindowsSamples.FileServer();
            host.Groups.Add(new WindowsGroup { Name = "DL_Paie_LM", Description = PayrollFolder + " : lecture et modification", Scope = WindowsGroupScope.DomainLocal });
            host.Group("G_RH")!.Groups.Add("DL_Paie_LM");
            host.Find(Parent)!.Children.Add(NtfsNode.Directory("Paie", Admins).With(
                NtfsNode.File("primes.xlsx", Admins),
                // Un ancien réglage oublié : ce fichier n'hérite déjà plus de son dossier
                NtfsNode.File("primes-2025.xlsx", Admins, Allow(Admins, "F", AceInheritance.None), Allow("DL_Compta_LM", "M", AceInheritance.None)).Protected()));
            return new SmarxLab
            {
                Id = "windows-heritage-paie",
                Level = LabLevel.Intermediate,
                DurationMinutes = 25,
                Title = L("Le dossier Paie que toute la comptabilité lit", "The payroll folder all of accounting can read"),
                Statement = L(
                    """
                    # Le dossier Paie que toute la comptabilité lit

                    Le dossier `D:\Partages\Compta\Paie` a été créé dans celui de la comptabilité : il en hérite les autorisations. alice, comptable, lit donc les primes de tout le monde. Seul le service RH (le groupe **G_RH**, dont bob) doit y accéder ; le groupe de domaine local **DL_Paie_LM** a été créé pour cela, et G_RH en est déjà membre.

                    bob est aussi comptable : ce que vous **refusez** à la comptabilité, vous le lui refusez à lui aussi.

                    ## Le besoin

                    - alice n'accède plus ni au dossier `Paie`, ni à `primes.xlsx`, ni à `primes-2025.xlsx` ;
                    - bob liste le dossier et modifie les deux fichiers ;
                    - les administrateurs du serveur gardent la main ;
                    - les autorisations nomment des groupes de domaine local, comme partout sur ce serveur ;
                    - ni `D:\Partages\Compta`, ni les comptes ne changent.
                    """,
                    """
                    # The payroll folder all of accounting can read

                    The `D:\Partages\Compta\Paie` folder was created inside the accounting one: it inherits its permissions. So alice, an accountant, reads everybody's bonuses. Only the HR department (the **G_RH** group, including bob) should have access; the domain local group **DL_Paie_LM** was created for this, and G_RH is already a member.

                    bob is an accountant too: whatever you **deny** to accounting, you deny to him as well.

                    ## The need

                    - alice no longer has access to the `Paie` folder, `primes.xlsx` or `primes-2025.xlsx`;
                    - bob lists the folder and modifies both files;
                    - the server's administrators keep control;
                    - the permissions name domain local groups, as everywhere on this server;
                    - neither `D:\Partages\Compta` nor the accounts change.
                    """),
                Start = new SmarxDocument { Windows = [host] },
                Objectives =
                [
                    Win("o1", 2, "alice", "List", PayrollFolder, false, L("alice ne liste pas le dossier Paie", "alice does not list the Paie folder"),
                        L("Une autorisation héritée ne se supprime pas dans le dossier : il faut d'abord qu'il n'hérite plus.", "An inherited permission cannot be removed in the folder: the folder must first stop inheriting.")),
                    Win("o2", 2, "alice", "Read", Bonuses, false, L("alice ne lit pas primes.xlsx", "alice does not read primes.xlsx"),
                        L("primes.xlsx hérite de Paie : il suivra son dossier.", "primes.xlsx inherits from Paie: it will follow its folder.")),
                    Win("o3", 2, "alice", "Read", LastYear, false, L("alice ne lit pas primes-2025.xlsx", "alice does not read primes-2025.xlsx"),
                        L("Ouvrez les paramètres de sécurité avancés de ce fichier : hérite-t-il de son dossier ?", "Open this file's advanced security settings: does it inherit from its folder?")),
                    Win("g1", 0, "bob", "List", PayrollFolder, true, L("bob liste le dossier Paie", "bob lists the Paie folder"), None, true),
                    Win("g2", 0, "bob", "Write", Bonuses, true, L("bob modifie primes.xlsx", "bob modifies primes.xlsx"), None, true),
                    Win("g3", 0, "bob", "Write", LastYear, true, L("bob modifie primes-2025.xlsx", "bob modifies primes-2025.xlsx"), None, true),
                    Win("g4", 0, "Administrator", "Write", Bonuses, true, L("Les administrateurs modifient primes.xlsx", "Administrators modify primes.xlsx"), None, true),
                    Win("g5", 0, "Administrator", "Write", LastYear, true, L("Les administrateurs modifient primes-2025.xlsx", "Administrators modify primes-2025.xlsx"), None, true),
                    Objective("g6", 0, L("Les autorisations de Paie suivent AGDLP", "The permissions of Paie follow AGDLP"), None,
                        new SmarxCheck { Type = SmarxCheckType.Hygiene, System = windows, Rule = SmarxHygieneRule.DomainLocalOnly, Path = PayrollFolder }, guard: true),
                    Objective("g7", 0, L(@"D:\Partages\Compta ne change pas", @"D:\Partages\Compta does not change"), None,
                        new SmarxCheck { Type = SmarxCheckType.PathUnchanged, System = windows, Path = Parent }, guard: true),
                    AccountsUnchanged("g8", windows)
                ],
                Questions =
                [
                    Question("q1", L("En désactivant l'héritage, Windows propose « Convertir » ou « Supprimer ». Que fait « Convertir » ?", "When you disable inheritance, Windows offers “Convert” or “Remove”. What does “Convert” do?"),
                        None,
                        Choice("a", L("Il recopie les autorisations héritées en autorisations explicites, qu'on peut ensuite modifier", "It copies the inherited permissions as explicit ones, which can then be edited"), true),
                        Choice("b", L("Il retire toutes les autorisations héritées", "It removes every inherited permission")),
                        Choice("c", L("Il applique les autorisations du dossier à ses fichiers", "It applies the folder's permissions to its files"))),
                    Question("q2", L("Pourquoi un refus pour DL_Compta_LM ne convient-il pas ici ?", "Why is a deny for DL_Compta_LM not suitable here?"),
                        L("Regardez les groupes de bob.", "Look at bob's groups."),
                        Choice("a", L("bob est aussi comptable : le refus l'emporterait sur l'autorisation des RH", "bob is an accountant too: the deny would win over the HR permission"), true),
                        Choice("b", L("Un refus ne s'applique jamais à un groupe", "A deny never applies to a group")),
                        Choice("c", L("Une autorisation l'emporte toujours sur un refus", "An allow always wins over a deny"))),
                    Question("q3", L("Un fichier dont l'héritage est désactivé est dans un dossier dont vous changez les autorisations. Que devient-il ?", "A file with inheritance disabled sits in a folder whose permissions you change. What happens to it?"),
                        None,
                        Choice("a", L("Il suit son dossier", "It follows its folder")),
                        Choice("b", L("Rien : il garde ses propres autorisations", "Nothing: it keeps its own permissions"), true))
                ]
            };

            SmarxObjective Win(string id, int points, string account, string operation, string path, bool allowed, LocalizedText title, LocalizedText hint, bool guard = false) =>
                Access(id, points, account, operation, path, allowed, title, hint, guard, SmarxSystem.Windows);
        }
    }
}
