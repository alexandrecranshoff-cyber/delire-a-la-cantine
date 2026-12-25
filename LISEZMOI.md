# Versions Unity construites

Branche de dépôt seulement : les fichiers construits sur le PC (Unity ne tourne pas dans GitHub Actions sans licence).
- `web/` : version navigateur (Build.WebGL), envoyée dans htdocs/cantine/.
- `pc/delire_a_la_cantine_pc_windows.zip` : version Windows (Build.Windows), proposée au téléchargement.

Le workflow « Versions du jeu » prend ces fichiers quand `deploiement/moteur` vaut `unity` sur main.
