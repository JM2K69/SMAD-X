# Tous les comptes du domaine dans un groupe privilégié

## Ce que l'audit a détecté
Un groupe dont tout le monde est membre sans y avoir été ajouté (**Domain Users**, **Domain Computers**, **Domain Guests**…) est placé, directement ou par imbrication, dans un groupe qui donne le contrôle du domaine.

## Pourquoi c'est dangereux
C'est la pire erreur d'appartenance possible : chaque utilisateur, du stagiaire au compte de service, devient administrateur. Un seul mot de passe volé suffit, sans aucune attaque.

Elle se voit mal. Domain Users est le **groupe principal** des utilisateurs (`primaryGroupID`) : AD ne l'inscrit pas dans `memberOf`, et la fiche d'un compte ne montre donc rien d'anormal. SDProp ne suit pas non plus le groupe principal : ces comptes devenus administrateurs gardent `adminCount` à 0 et ne sont pas protégés.

## Comment corriger
Retirer le groupe du groupe privilégié (onglet **Membre de**), puis donner le droit qui manquait à un groupe créé pour ce besoin. Changer ensuite les mots de passe des comptes sensibles et chercher ce qui a été fait pendant que la porte était ouverte : sur un vrai domaine, on le traite comme un incident.
