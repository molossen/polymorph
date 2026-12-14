# Polymorph · Timecycles MLO
Fonctionnalité en test sur la branche principale, absente de la version 2.2.5. Le module FiveM est facultatif. L’export fonctionne hors connexion.

## Créer une ambiance

1. Ouvre Polymorph.exe depuis une compilation de la branche principale ou une archive de test incluant les timecycles. Travaille sur une copie de ton projet.
2. Dans GTA → MLO → Ambiance personnalisée, choisis la pièce puis « Créer un timecycle ».
3. Pars de Clair, Équilibré ou Sombre. Les cinq curseurs indiquent la position dans la plage proposée. Par exemple, 50 % de lumière intérieure correspond à un multiplicateur de 1. Les préréglages sont des points de départ.
4. Ajuste la lumière naturelle et intérieure, les ombres de contact, les bords sombres et la désaturation. « Rétablir » abandonne le profil personnalisé de cette pièce. Enregistre le projet .mmx pour garder tes réglages.

## Voir le résultat dans FiveM

Le rendu de référence est celui du jeu. L’aperçu requiert un MLO déjà chargé et une pièce dont le nom correspond à celui du projet. Si la pièce vient d’être créée ou renommée, déploie d’abord sa géométrie sur le serveur de test. L’aperçu ne modifie ni les portails ni les lumières placées dans la scène.

### Configuration initiale du serveur de développement

Copie le dossier complet Assets/pm_tc_preview de la version de test dans les ressources d’un serveur de développement local. Garde son nom. Dans le server.cfg de test, autorise uniquement le testeur en remplaçant IDENTIFIANT par sa licence FiveM.

~~~cfg
add_ace identifier.license:IDENTIFIANT command.pmtc allow
ensure pm_tc_preview
~~~

Prépare le serveur à vide. Ne relance jamais une map avec un joueur connecté ou pendant un essai en cours. Aucun accès HTTP ou port supplémentaire à configurer.

### Pendant le réglage

1. Clique sur « Aperçu dans FiveM ». Sélectionne le dossier pm_tc_preview de ton serveur, celui qui contient server.js. Le serveur et Polymorph doivent accéder aux mêmes fichiers et avoir leurs horloges synchronisées.
2. Garde le panneau ouvert et la fenêtre active ou visible. Entre dans la bonne pièce du bon bâtiment, puis tape /pmtc dans le chat. Les diagnostics sont dans la console F8. Si plusieurs MLO ont une pièce du même nom, c’est ta position au moment de la commande qui détermine la cible. Plusieurs instances du même intérieur peuvent partager sa définition sur le client.
3. Déplace un curseur. Seuls les clients autorisés qui ont lancé la commande reçoivent le profil. Compare à heure, météo, caméra et pack graphique identiques.
4. Tape /pmtc pour rétablir l’ambiance précédente. En quittant la pièce ou en arrêtant l’envoi, la restauration est prévue automatiquement sous quelques secondes. Une nouvelle activation nécessite /pmtc.

## Export final et validation

Exporte le MLO complet dans un dossier de test. Polymorph donne un nom distinct à chaque profil et écrit sa référence dans le YTYP. Le fichier stream/mlo/<ressource>_timecycles.xml est déclaré dans fxmanifest.lua avec files et TIMECYCLEMOD_FILE. Le module de prévisualisation reste séparé. Pour réimporter les réglages, conserve le XML à côté du YTYP. Un XML généré est régénéré au prochain export, conserve tes modifications manuelles ailleurs.

Le test de référence consiste à comparer trois captures depuis le même point, d’abord sans aperçu, puis avec aperçu et enfin avec l’export chargé sans le module. Contrôle les pièces voisines et la transition à la porte de jour puis de nuit. Valide également le chargement du XML dans stream/mlo sur la version de FiveM ciblée. Le comportement en jeu reste à confirmer.
