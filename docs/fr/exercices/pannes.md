# Pannes : une séance de gestion d'incidents

Chaque apprenant reçoit un **ticket** et une **vraie machine virtuelle en panne**. Il cherche la cause, répare et rédige un compte rendu. Une correction Pester vérifie la réparation. SMAE-X prépare toute la séance : bouton **Pannes...** de l'en-tête.

![Préparer une séance de pannes](../assets/screens/smaex-faults.png)

*Capture : apprenants fictifs ; le titre des pannes, les tickets et les réparations, que la fenêtre affiche, sont masqués ici.*

!!! warning "Réservé aux enseignants, et à essayer avant une séance"
    Chaque tirage possible a été joué et corrigé sur un contrôleur de domaine Windows Server 2022 en anglais, avec Windows PowerShell 5.1. Un serveur en français ou une autre version n'ont pas encore été essayés : faites-le sur une machine virtuelle à vous. Les scripts sont **réservés aux enseignants** : ils nomment les pannes et leurs réparations.

## Préparer la séance

1. Cochez les pannes à mettre au tirage. Chacune montre le ticket que lira l'apprenant et la réparation attendue.
2. Écrivez la liste des apprenants, un par ligne, et le nombre de pannes par apprenant.
3. **Écrire le dossier...** crée les tickets et les scripts.

Le **tirage** donne une combinaison différente à chacun, tant que la classe ne dépasse pas le nombre de combinaisons (14 avec les six pannes, deux par apprenant). La même **graine** et la même liste redonnent le même tirage. Le droit NTFS et le droit de partage ne tombent jamais ensemble : leurs symptômes se confondraient.

Six pannes sont prévues : DNS du poste, service, droit NTFS, droit de partage, GPO, compte. La fenêtre et la notice donnent pour chacune la cause et la réparation attendue ; cette page, que vos apprenants peuvent lire, ne les donne pas.

## Le dossier écrit

| Dossier | Contenu |
|---|---|
| `Tickets a distribuer` | un ticket par apprenant, avec la trame du compte rendu, sans la cause |
| `Reserve a l'enseignant` | la notice (tirage, barème, réparations) et, par apprenant, `Pannes.ps1`, `Evaluer.ps1` et `Evaluation.Tests.ps1` |

## Mettre une machine en panne

Sur le contrôleur de domaine du labo, en administrateur du domaine :

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\Pannes.ps1 Preparer labo.local
```

`Preparer` crée le décor des tickets : l'OU Agence, le compte c.morel (avec le mot de passe que vous tapez), le groupe GG_Compta, le partage Compta, la GPO Bureau Agence. Il ne remplace rien : si l'un de ces noms existe déjà, il s'arrête. Prenez ensuite un **point de contrôle**, puis :

```powershell
.\Pannes.ps1 Injecter labo.local -PointDeControle 'Avant les pannes'
```

`Injecter` vérifie que tout marche, met en panne, puis vérifie que les pannes se voient et que le reste marche toujours. `Verifier` montre l'état, `Remettre` répare. Le plus sûr pour remettre la machine à neuf reste le point de contrôle.

Le script **refuse** une machine physique, un domaine dont vous n'avez pas tapé le nom, et une injection sans nom de point de contrôle. Il ne peut pas vérifier que ce point de contrôle existe : c'est à vous de le prendre.

!!! tip "Le script contient les réponses"
    Retirez-le de la machine virtuelle avant de la donner. L'injection laisse aussi des traces dans l'historique de PowerShell et dans les journaux de Windows. Depuis l'hôte Hyper-V, `Invoke-Command -VMName` avec `-FilePath` n'y laisse ni le script ni l'historique ; la notice donne la commande. Les journaux gardent leurs traces.

## Corriger

Copiez `Evaluer.ps1` et `Evaluation.Tests.ps1` de l'apprenant sur sa machine virtuelle, puis lancez `.\Evaluer.ps1` ([Pester 5](smae-x.md#4-generer-la-correction) est nécessaire). Si le DNS n'est pas réparé, la correction peut prendre une minute. Le barème :

- **trois points par panne** : deux si l'utilisateur peut de nouveau travailler, un de plus si la réparation est propre, c'est-à-dire si elle rend l'accès sans ouvrir plus que nécessaire ni affaiblir la sécurité ;
- **un point** si rien d'autre n'est cassé, à condition d'avoir réparé au moins une panne ;
- ce qui n'a pas pu être lu s'affiche **Non lu**, sans point : à vous de trancher.

Le compte rendu se note à part, à la main.
