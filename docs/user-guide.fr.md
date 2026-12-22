# Guide de l’utilisateur de Typedown

Typedown est un éditeur Markdown WYSIWYG pour Windows : pendant que vous écrivez, vous voyez la page mise en forme, et ce qui est enregistré est un simple fichier texte `.md` que n’importe quel éditeur peut ouvrir.

Ce guide porte sur la version 1.4. Les noms des menus et des paramètres sont donnés tels qu’ils apparaissent dans l’interface en français ; vous pouvez changer la langue de l’interface dans **Paramètres → Général**.

- [1. Prise en main](#1-prise-en-main)
- [2. Quatre modes](#2-quatre-modes)
- [3. Mise en forme et raccourcis](#3-mise-en-forme-et-raccourcis)
- [4. Images](#4-images)
- [5. Mise en ligne des images](#5-mise-en-ligne-des-images)
- [6. Thèmes](#6-thèmes)
- [7. Exporter, imprimer et partager](#7-exporter-imprimer-et-partager)
- [8. Dossiers distants (WebDAV / S3)](#8-dossiers-distants-webdav--s3)
- [9. FAQ](#9-faq)

---

## 1. Prise en main

**Ouvrir un fichier** : Fichier → Ouvrir (Ctrl+O), ou faites glisser un fichier `.md` dans la fenêtre. Chaque document a son propre onglet ; passez d’un onglet à l’autre avec Ctrl+Tab / Ctrl+Shift+Tab et fermez-en un avec Ctrl+W. La molette de la souris au-dessus de la barre d’onglets change aussi d’onglet : après le dernier, elle revient au premier ; si **Paramètres → Général → La molette fait le tour des onglets** est désactivé, elle s’arrête à chaque extrémité.

**Ouvrir un dossier** : Fichier → Ouvrir le dossier. La barre latérale à gauche (Ctrl+Shift+L l’affiche ou la masque ; **Paramètres → Apparence → Barre latérale à droite** la place à droite) comporte deux pages :

- **Fichiers** : les documents du dossier. Un simple clic affiche un aperçu du fichier (l’onglet est remplacé quand vous ouvrez un autre fichier) ; un double clic l’ouvre vraiment. La loupe en haut de la barre latérale lance une recherche dans tout le dossier (Ctrl+Shift+F) : les noms de fichiers et de dossiers sont listés d’abord, sous Noms de fichiers, puis les fichiers dont le texte contient les mots, sous Contenu, au fur et à mesure qu’ils sont trouvés. Un fichier dont le nom et le texte correspondent tous deux n’est listé qu’une fois, sous Noms de fichiers, avec la mention « Le contenu correspond aussi ». Noms de fichiers en montre cinq jusqu’à ce que vous choisissiez Afficher les… ; l’en-tête d’un groupe le replie. Un clic sur un dossier l’affiche dans l’arborescence Fichiers ; un clic sur un fichier l’ouvre et y retrouve les mots si son texte correspondait. La recherche porte d’abord sur le dossier du document au premier plan, puis sur le dossier affiché par l’arborescence Fichiers ; quand le document n’est pas dans ce dossier, les fichiers voisins sont listés précédés du nom de leur dossier Les deux boutons à droite du nom du dossier, en haut du volet, créent un **Nouveau fichier** ou un **Nouveau dossier** dans ce dossier ; l’espace laissé sous la dernière ligne de l’arborescence offre la même chose par un clic droit.
- **Plan** : les titres du document en cours ; cliquez sur l’un d’eux pour y aller. Pendant que vous écrivez (en mode source aussi), le titre sous lequel vous vous trouvez est mis en évidence

**Enregistrer** : Ctrl+S ; Enregistrer sous se fait avec Ctrl+Shift+S. Au premier enregistrement d’un nouveau document, le nom de fichier proposé est son premier titre de niveau 1 (`# Titre`). Les modifications non enregistrées sont sauvegardées régulièrement et, si l’application se ferme de façon inattendue, elles sont restaurées à la prochaine ouverture. Au démarrage suivant, les onglets ouverts la dernière fois reviennent automatiquement. Fermer un document qui a des modifications non enregistrées demande s’il faut les enregistrer ; si **Paramètres → Général → Conserver les modifications non enregistrées à la fermeture** est activé, la question n’est pas posée et les documents non enregistrés reviennent tels quels, toujours marqués comme non enregistrés.

**Un fichier modifié par un autre programme** : il est rechargé (**Recharger automatiquement en cas de modification externe**), après confirmation (**Demander avant de recharger**). Si cette dernière option est désactivée, un document sans modifications non enregistrées de votre part est chargé depuis le disque immédiatement, sans fenêtre ; s’il a des modifications non enregistrées, la question est quand même posée, pour que rien de votre texte ne soit perdu. Pour charger malgré tout la version du disque, sans question, activez **Recharger un fichier modifié sur le disque même avec des modifications non enregistrées** (désactivé par défaut) : vos modifications sont conservées dans une copie que Ctrl+Z fait revenir. Quand la question est posée et que vous avez vos propres modifications, aucune des deux versions n’est perdue : **Garder la mienne** est le choix par défaut (Enter), et la version du disque est enregistrée en copie ; avec **Recharger**, c’est la vôtre qui est enregistrée en copie, et Ctrl+Z la fait revenir. Les copies se trouvent dans le dossier Backup\Kept des données de l’application ; la question en indique le chemin complet. Un enregistrement qui découvre que le fichier a été modifié par un autre programme sans que cela ait été remarqué (par exemple parce que **Recharger automatiquement en cas de modification externe** était alors désactivé) demande aussi confirmation au lieu d’écraser le fichier, et l’enregistrement automatique n’écrit rien tant que la question est ouverte. Un document rouvert reprend là où vous en étiez (**Mémoriser la position du curseur**). Ces trois options se trouvent dans **Paramètres → Général**.

**Encodages des fichiers** : un fichier sans BOM est lu dans l’encodage que révèle son contenu : UTF-8, GBK / GB18030, Big5, Shift-JIS, EUC-KR, Windows-1251 / 1252, ou UTF-16 sans marque. Un fichier qui ne peut pas être relu à l’identique n’est jamais écrasé par l’enregistrement automatique, et un enregistrement manuel demande d’abord s’il faut l’enregistrer en UTF-8 ; l’élément d’encodage de la barre d’état permet de le rouvrir dans un autre encodage.

**Paramètres** : Ctrl+, ou la roue dentée en haut à droite de la fenêtre.

**Application par défaut** : le programme d’installation vous laisse choisir si les fichiers `.md` s’ouvrent par défaut avec cette application ; dans tous les cas, elle figure dans « Ouvrir avec » et dans les Applications par défaut de Windows. La désinstallation l’en retire.

Le menu **Aide** : **Guide de l'utilisateur** (ce guide), **Raccourcis** (la page des raccourcis dans les paramètres), les commentaires (voir la section 9) et **À propos**.

**Page d’accueil** : un onglet vide affiche la page d’accueil : un nouveau document, ouvrir un fichier ou un dossier, vos favoris, et les fichiers et dossiers ouverts récemment. Il suffit de commencer à taper pour écrire dans le document vide. Fichier → Accueil (Ctrl+Shift+H) ou le ⌂ à gauche de la barre d’onglets la fait revenir sans rien fermer. Elle peut être désactivée dans Paramètres → Général → Démarrage.

**Fichiers récents et favoris** : Fichier → Ouvrir un fichier récent liste les fichiers et, dans son sous-menu Dossiers, les dossiers. Chaque entrée affiche le nom et le dossier qui le contient ; survolez-la pour voir le chemin complet. Un fichier ou un dossier qui n’existe plus est grisé. Cliquez avec le bouton droit sur une entrée (ou appuyez sur Delete) pour la retirer ; **Effacer les fichiers récents**, et **Effacer les dossiers récents** dans le sous-menu Dossiers, vident les deux listes une à une. Dans **Paramètres → Général**, vous pouvez désactiver **Mémoriser les fichiers ouverts récemment**, ou vider les deux listes d’un coup avec **Effacer les fichiers et dossiers récents**. Cliquez avec le bouton droit sur un fichier ou un dossier de la barre latérale, ou sur un onglet, pour l’ajouter à vos favoris, qui apparaissent au-dessus de l’arborescence ; pour le dossier affiché par l’arborescence, cliquez avec le bouton droit sur l’espace libre de l’arborescence ou sur le nom du dossier en haut de la barre latérale → **Ajouter aux favoris**. Un fichier ou un dossier supprimé depuis l’arborescence (clic droit → **Supprimer**) va dans la Corbeille et disparaît de l’arborescence, et un document ouvert aussi. Le nom du dossier en haut de la barre latérale ouvre un menu pour remonter d’un niveau, aller à un dossier parent, ou à un dossier favori ou récent.

**Autres paramètres utiles** :

- **Paramètres → Apparence → Mode compact** : la barre de menus et le titre sur la même ligne
- **Paramètres → Apparence → Animations de fenêtre** (désactivé par défaut) : désactivées, les pages, la barre latérale et les menus apparaissent immédiatement, et les paramètres s’ouvrent et se ferment plus vite ; activées, les pages glissent et les menus apparaissent en fondu
- **Paramètres → Général → Autoriser l'automatisation locale** (désactivé par défaut) : les programmes que vous lancez sur cet ordinateur peuvent lire et modifier les documents ouverts ; le titre de la fenêtre indique quand l’un d’eux est connecté. **Surligner les modifications faites par des programmes** met brièvement en évidence le texte qu’un tel programme a modifié
- **Paramètres → Général → Libérer la mémoire en réduisant la fenêtre** (désactivé par défaut) : l’éditeur d’une fenêtre réduite rend la mémoire qu’il peut (environ 1 Go avec un long document) ; la fenêtre peut mettre un peu plus de temps à revenir
- **Paramètres → Général → Éditeur Markdown par défaut** : **Ouvrir les applications par défaut** ouvre Applications par défaut dans les Paramètres Windows, où vous choisissez cette application pour les fichiers `.md` (Windows ne laisse pas une application se définir elle-même par défaut : vous la choisissez là une fois)

---

## 2. Quatre modes

| Mode | Comment l’activer | À quoi il sert |
|---|---|---|
| Édition visuelle | Par défaut | WYSIWYG : vous écrivez directement sur la page mise en forme |
| Mode code source | Affichage → Mode code source, Ctrl+/ | Modifier le Markdown brut |
| Mode lecture | Affichage → Mode lecture, Ctrl+Shift+R | Lecture seule, pour que rien ne change par accident ; vous pouvez toujours sélectionner et copier |
| Mode focus / Mode machine à écrire | F8 / F9 | Le mode focus estompe les autres paragraphes ; le mode machine à écrire garde la ligne en cours au milieu de l’écran |

Dans les fichiers texte brut (`.txt`, `.text`, `.log`, et les fichiers de configuration et de données : `.ini`, `.cfg`, `.conf`, `.json`, `.toml`, `.yaml`, `.yml`, `.xml`, `.csv`, `.tsv`), aucun Markdown n’est interprété : en édition visuelle, ils sont présentés comme de la prose (sans numéros de ligne), en mode code source comme du code (avec numéros de ligne), sans `#` ni `*` mis en évidence dans l’un ou l’autre, et vous passez de l’un à l’autre comme d’habitude ; ils sont enregistrés exactement tels qu’ils étaient, à part ce que vous modifiez. Une partie délimitée par ` ```md ` ou ` ```markdown ` est rendue en Markdown en édition visuelle, ses lignes réapparaissant quand le curseur y entre ; pour y mettre un bloc de code, délimitez la partie avec une clôture plus longue (` ````md `) ou des tildes (`~~~md`).

**L’avis lors de votre première modification visuelle** : certaines façons d’écrire sont réécrites quand on les modifie dans l’éditeur visuel (HTML brut, certaines formes de listes ou de tableaux). La première fois que vous modifiez un tel document en mode visuel, une carte en bas à droite indique ce qui peut être réécrit ; pour le garder tel quel, modifiez-le en mode source. **Ne plus afficher pour ce document** sur la carte la désactive pour ce document ; désactiver **Avertir quand la première modification en mode visuel peut réécrire du contenu** dans les paramètres la désactive pour tous.

**Modifier plusieurs endroits à la fois (mode source)** : Ctrl+clic ajoute un curseur à l’endroit cliqué ; Alt+glisser vers le haut ou le bas place un curseur sur chaque ligne parcourue ; Ctrl+D sélectionne le mot sous le curseur, et chaque nouvel appui ajoute son occurrence suivante. Ce que vous tapez ou effacez ensuite s’applique partout ; un seul Ctrl+Z annule le tout, et Échap revient à un seul curseur. Ctrl+D fonctionne aussi en édition visuelle : il sélectionne le mot sous le curseur, chaque nouvel appui ajoute son occurrence suivante (y compris en gras, dans les listes et les tableaux), et Ctrl+Shift+D lâche la dernière ajoutée pour prendre la suivante ; ce que vous tapez alors remplace chacune d’elles en gardant sa mise en forme (un mot en gras reste en gras), un seul Ctrl+Z l’annule, et Échap, un clic ou un déplacement du curseur y met fin. En édition visuelle, tous les endroits reçoivent le même texte : ce ne sont pas des curseurs que l’on peut modifier séparément. Avec « Dans la sélection uniquement » activé dans la barre de recherche, Ctrl+D ne cherche que dans cette plage. En mode source, Ctrl+Shift+D saute aussi. Alt+↑/↓ déplace la ligne du curseur (ou les lignes sélectionnées) d’une ligne vers le haut ou le bas, et Maj+Alt+↑/↓ les copie au-dessus ou en dessous. En édition visuelle, Alt+↑/↓ déplace le bloc du curseur (paragraphe, titre, tableau, bloc de code, etc. ; dans une liste, l’élément avec ses sous-éléments, sans sortir de sa liste) au-delà du bloc au-dessus ou en dessous, et Maj+Alt+↑/↓ le copie au-dessus ou en dessous.

F11 active ou désactive le plein écran.

Dans **Paramètres → Éditeur**, quelques paramètres changent ce que vous voyez :

- **Police** : **Choisir…** à côté liste toutes les polices installées sur l’ordinateur, chacune affichée dans son propre style, avec un champ au-dessus pour les rechercher ; la police choisie passe en premier, et les polices de secours écrites après elle (une police chinoise, par exemple) restent
- **Toujours afficher les marques Markdown** : les marques Markdown (`**`, `#`, l’adresse d’un lien) s’affichent dans chaque paragraphe, pas seulement là où se trouve le curseur
- **Afficher les lignes vides supplémentaires** : les lignes vides entre les paragraphes prennent aussi de la place en mode lecture et dans les exports HTML et PDF, comme pendant l’édition ; le fichier lui-même n’est pas modifié
- **Joindre les lignes d’un paragraphe** : comment un simple saut de ligne à l’intérieur d’un paragraphe (fait avec Shift+Enter, par exemple) s’affiche en mode lecture et dans tous les exports (HTML, PDF, image, Copier en HTML). Désactivé (par défaut), il reste un saut de ligne, comme vous le voyez pendant l’édition ; activé, il s’affiche comme une espace, comme le prévoit Markdown, sans espace entre des caractères chinois ou japonais. Dans les deux cas, pour garder un saut, terminez la ligne par deux espaces ou une barre oblique inverse. Pendant l’édition, les lignes s’affichent toujours telles qu’elles sont dans le fichier, et le fichier n’est pas modifié
- **\( \) et \[ \] comme délimiteurs de formules** : en plus de `$…$` et `$$…$$`, les délimiteurs LaTeX `\(…\)` (en ligne) et `\[…\]` (un bloc : `\[` et `\]` sur des lignes à part, ou une ligne entière `\[ … \]`) s’affichent aussi comme des formules, et sont exportés comme des formules ; l’enregistrement conserve les délimiteurs tels qu’ils sont écrits. Désactivé par défaut : `\(` et `\[` sont alors des crochets échappés, comme dans Markdown. Une formule sans aucun délimiteur (copiée depuis un OCR, par exemple) ne peut pas être distinguée du texte : ajoutez `$$` ou `\[ \]` autour
- **Exposant et indice** (désactivé par défaut) : activé, `^texte^` s'affiche en exposant et `~texte~` en indice (sans espace à l'intérieur : `x^2^`, `H~2~O`), aussi dans les exportations et les copies ; `~~texte~~` reste barré et le fichier n'est pas modifié. Désactivé par défaut car un `~` ou un `^` isolé est courant dans un texte ordinaire (`1~6`)
- **Nouveau depuis le presse-papiers** (menu Fichier, Alt+Shift+N) : un nouvel onglet où le texte du presse-papiers est collé et affiché – collé comme le fait Ctrl+V (la mise en forme d’une page web devient du Markdown) ; s’il n’y a pas de texte dans le presse-papiers, l’application le signale et ne crée pas d’onglet. Paramètres > Général > « Nouveau depuis le presse-papiers » dans les autres programmes aussi (désactivé par défaut) : la touche fonctionne alors dans n’importe quel programme, et la fenêtre passe au premier plan ; la touche se change dans Raccourcis, et une touche déjà prise par un autre programme est signalée. L’application doit être en cours d’exécution (sans fenêtre ouverte, activez Maintenir l'exécution)
- **Rechercher des mises à jour** (Paramètres > À propos) : indique si une version plus récente est sortie, avec sa page de téléchargement ; rien n’est téléchargé ni installé. « Rechercher automatiquement des mises à jour (une fois par jour) » est désactivé par défaut ; activé, un démarrage vérifie une fois par jour, et une version plus récente est signalée en bas à droite de la fenêtre. Uniquement dans les versions qui ont un flux de publication ; une version installée depuis le Microsoft Store est mise à jour par le Store et n’affiche rien de tout cela
- **Numéros de ligne dans les blocs de code** : des numéros à côté des lignes d’un bloc de code. Quand ils sont activés, une longue ligne dans un bloc de code ne revient plus à la ligne ; elle défile horizontalement. Les numéros ne sont ni écrits dans le fichier, ni copiés, ni imprimés
- **Défiler au-delà de la fin** : la page continue de défiler jusqu’à ce que la dernière ligne soit au milieu de la fenêtre, pour qu’elle ne reste plus collée en bas pendant que vous écrivez (le mode machine à écrire le fait déjà)
- **Tout sélectionner par étapes** : Ctrl+A sélectionne d’abord le paragraphe où se trouve le curseur, puis la liste, la citation ou l’autre bloc qui l’entoure, un niveau à la fois, et enfin tout le document (en mode source : le paragraphe, puis le document). Activé par défaut ; désactivé, Ctrl+A sélectionne tout d’un coup
- **Touches Vim** : Vim en mode code source (`:w` enregistre, `:q` ferme l’onglet) ; j/k, gg/G, ]] et / pour se déplacer en mode lecture. Pas en édition visuelle

En mode lecture, le menu contextuel ne propose que la copie et Sélectionner tout :

- **Copier** : conserve la mise en forme quand vous collez dans Word ou dans un e-mail
- **Copier en texte brut** : supprime le balisage Markdown et copie le texte tel qu’il apparaît sur la page

Pendant l’édition, le menu contextuel propose aussi **Copier en Markdown** (Ctrl+Shift+C), qui copie le Markdown brut. Au clavier, la touche menu ou Shift+F10 ouvre le menu contextuel à l’emplacement du curseur.

**Copier les diagrammes, les formules et les tableaux** : survolez un diagramme, un bloc mathématique ou un tableau, et un bouton de copie apparaît en haut à droite. Un diagramme est copié comme une image : une image dans Word, et de nouveau son Markdown quand il est recollé ici. Une formule collée dans Word est une équation que vous pouvez continuer à modifier ; un tableau collé dans Word ou dans un autre éditeur de texte enrichi est un tableau. Un clic droit sur un tableau propose aussi **Copier le tableau** (pas en mode code source).

**Copier un tableau en texte** : faites un clic droit dans un tableau et choisissez **Copier le tableau en** > **Texte brut**, **CSV** ou **TSV**, dans l'éditeur visuel, le mode lecture et le mode code source. Le texte brut aligne les colonnes avec des espaces et trace une ligne sous l'en-tête, pour les e-mails, les messageries et les commentaires de code ; CSV et TSV sont pour les tableurs et les programmes (un tableur colle le TSV en cellules). Les liens, le code et le gras des cellules donnent leur texte, `\|` devient `|`, et un `<br>` est un saut de ligne en texte brut et en CSV, une espace en TSV. Sélectionnez d'abord quelques cellules (en les faisant glisser, ou en sélectionnant d'une cellule à une autre) et le menu devient **Copier les cellules sélectionnées en**, qui ne copie qu'elles.

**La barre d’état** (en bas de la fenêtre ; Affichage → Barre d'état l’active et la désactive) :

- **Bouton de mode** : son icône indique le mode en cours (visuel, code source, lecture) ; un clic liste les modes. L’œil à côté passe en mode lecture en un clic, et l’étiquette « Mode lecture » vous ramène au mode d’où vous veniez (le mode code source si c’est là que vous étiez)
- **Titre en cours** : le titre sous lequel se trouve le curseur ; un clic ouvre le plan
- **Encodage et fins de ligne** : par exemple « UTF-8 · LF ». Un clic permet de changer les fins de ligne (LF / CRLF), de convertir le fichier en UTF-8, ou de rouvrir un fichier sans BOM dans un autre encodage comme GB18030 ou Big5 (pas tant qu’il y a des modifications non enregistrées). Masqué par défaut : cliquez avec le bouton droit sur la barre d’état pour l’afficher
- **État de l’enregistrement** : Enregistré / Non enregistré / Enregistrement automatique en pause. Survolez-le pour savoir pourquoi l’enregistrement automatique est en pause (par exemple, un fichier qui n’a pas pu être lu sans perte) ; un clic enregistre
- **Nombre de mots** : compté sur le texte que vous voyez sur la page (sans balisage Markdown ni adresses de liens ; chaque caractère han ou kana compte pour un mot) ; s’il y a une sélection, il porte sur la partie sélectionnée. Un clic affiche le détail : caractères avec et sans espaces, caractères CJC, paragraphes, titres, images, liens et une estimation du temps de lecture, et permet de choisir si la barre d’état affiche les caractères ou les mots
- **Notifications** (la cloche) : les avis apparus en bas à droite pendant cette session – un export écrit, une copie non effectuée, la réécriture à la première modification, une nouvelle version – du plus récent au plus ancien, avec leurs boutons (Ouvrir l'emplacement du fichier, par exemple) ; un point sur la cloche tant que certains ne sont pas lus. Un avis que vous avez désactivé (« Ne plus afficher pour ce document ») ne s’affiche plus, mais figure toujours ici. Conservés jusqu’à la fermeture de l’application.

Cliquez avec le bouton droit sur la barre d’état pour choisir les éléments qu’elle affiche ; dans une fenêtre trop étroite pour tous, ceux qui ne tiennent pas passent dans le menu « ... » à droite.

---

## 3. Mise en forme et raccourcis

En édition visuelle, la syntaxe Markdown que vous tapez devient immédiatement de la mise en forme : `## ` en début de ligne crée un titre de niveau 2, `- ` commence une liste, `> ` une citation, trois accents graves un bloc de code et `$$` un bloc mathématique.

**Faire glisser les éléments de liste** : quand le pointeur est sur un élément de liste, une poignée (⋮⋮) apparaît à sa gauche ; maintenez la poignée et faites glisser l’élément vers le haut ou le bas de sa liste, avec les éléments imbriqués dessous ; pendant le glissement, allez vers la droite pour le placer sous l’élément du dessus, vers la gauche pour le remonter d’un niveau. Il peut aussi aller dans une autre liste du document (au-delà de paragraphes et de titres, ou dans une liste à l’intérieur d’une citation), où il prend la puce ou la numérotation de cette liste ; déposé en dehors des listes, entre deux paragraphes, il devient une liste à lui seul, d’un seul élément. Déposé juste à côté d’une liste qui a la même marque, il rejoint cette liste (une fois enregistrées, les deux se liraient de toute façon comme une seule). Près du bord haut ou bas de la fenêtre, la page défile, d’autant plus vite que vous êtes près du bord. Un trait indique où il arrivera et à quel niveau (en dehors des listes, le trait commence au bord gauche du texte) ; Esc annule le glissement, et un seul Ctrl+Z annule un déplacement, les deux listes revenant à leur état antérieur.

**Tableaux** : sélectionnez plusieurs cellules en faisant glisser, puis Ctrl+C / Ctrl+X les copie ou les coupe ; coller sur des cellules sélectionnées (des lignes et des colonnes copiées depuis Excel, par exemple) les remplit cellule par cellule. Ctrl+A dans une cellule sélectionne d’abord le texte de cette cellule.

**Gras, italique et les autres formats** (le menu contextuel, le menu **Format** et les raccourcis de la même façon) :

- Sur un mot qui a plusieurs formats (`***gras italique***`, `<u>**gras**</u>`), chacun apparaît enfoncé, et celui sur lequel vous appuyez est retiré, intérieur ou extérieur, en laissant les autres. Il en va de même quand les marques masquées sont aussi sélectionnées (avec Ctrl+A, par exemple).
- Sans sélection, avec seulement le curseur, Gras (ainsi qu’Italique, Souligné, Barré, Code en ligne et les autres) n’insère rien dans le document : le bouton apparaît enfoncé et ce que vous tapez ensuite prend ce format, comme dans Word ; si vous appuyez de nouveau, ou si le curseur est déplacé, il est abandonné. Un seul Ctrl+Z retire la saisie avec son format.
- Enter (ou Shift+Enter) à la fin d’un format HTML comme `<u>…</u>`, `<sub>` ou `<sup>` laisse la balise fermante avec le texte sur sa ligne ; la nouvelle ligne est sans format.

| Action | Raccourci |
|---|---|
| Titre 1–6 / Paragraphe | Ctrl+1 … Ctrl+6 / Ctrl+0 |
| Augmenter / diminuer le niveau de titre | Ctrl+= / Ctrl+- |
| Gras / italique / souligné | Ctrl+B / Ctrl+I / Ctrl+U |
| Barré | Alt+Shift+5 |
| Code en ligne | Ctrl+Shift+` |
| Lien / image | Ctrl+K / Ctrl+Shift+I |
| Effacer la mise en forme | Ctrl+\ |
| Liste numérotée / à puces / de tâches | Ctrl+Shift+[ / Ctrl+Shift+] / Ctrl+Shift+X |
| Citation / bloc de code / bloc mathématique / tableau | Ctrl+Shift+Q / Ctrl+Shift+K / Ctrl+Shift+M / Ctrl+Shift+T |
| Insérer un paragraphe avant / après | Ctrl+Shift+Enter / Ctrl+Enter |
| Tableau : ajouter une ligne en dessous / saut de ligne dans une cellule / sortir du tableau | Enter / Shift+Enter ou Alt+Enter / Ctrl+Enter |
| Rechercher / remplacer / suivant | Ctrl+F / Ctrl+H / F3 |
| Remplacer l’occurrence en cours / tout remplacer | Ctrl+Shift+1 / Ctrl+Alt+Enter |
| Poser ou retirer une marque / marque suivante / marque précédente | Ctrl+F2 / F2 / Shift+F2 |
| Coller en texte brut | Ctrl+Shift+V |
| Zoom avant / zoom arrière / réinitialiser le zoom | Ctrl+Shift+= / Ctrl+Shift+- / Ctrl+Shift+0 (Ctrl+molette zoome aussi) |
| Dernier onglet utilisé / onglet 1–9 | Alt+0 / Alt+1 … Alt+9 |
| Imprimer | Alt+Shift+P |

Vous pouvez changer chaque raccourci dans **Paramètres → Général → Raccourcis**. Pour passer à un onglet selon sa position, vous ne choisissez que les touches de modification ; les chiffres sont toujours 1–9.

Le dernier groupe de la page des raccourcis est **Touches d’édition (modification déconseillée)** : augmenter le retrait / cellule suivante du tableau (Tab), diminuer le retrait / cellule précédente (Shift+Tab), saut de ligne dans un paragraphe (Shift+Enter), saut de ligne dans une cellule de tableau (Alt+Enter), aller au début / à la fin du document (Ctrl+Home / Ctrl+End), fermer la barre de recherche, une boîte de dialogue ou un panneau (Esc), afficher l’aperçu de l’image sélectionnée (Space), ouvrir un lien (Ctrl+clic pendant l’édition ; vous ne choisissez que les touches de modification maintenues pendant le clic, et en mode lecture un simple clic l’ouvre), et sortir d’un tableau (Ctrl+Enter ; la même touche que **Insérer un paragraphe après** par défaut, et en changer une laisse l’autre telle quelle). Vous pouvez aussi les changer, même pour une seule touche sans modificateur ; le sélecteur avertit alors « Cette touche est souvent utilisée pendant l’édition. La modifier peut entrer en conflit avec vos habitudes ou avec d’autres programmes. » et vous laisse quand même confirmer ; **Rétablir la valeur par défaut** dans le sélecteur remet la touche d’origine (chaque raccourci l’a). Une fois qu’annuler, rétablir, tout sélectionner et les autres ont reçu d’autres touches, les anciens Ctrl+Z, Ctrl+Y et Ctrl+A ne font plus rien.

**Rechercher dans le document** : la barre de recherche indique à quelle occurrence vous êtes et combien il y en a. Son bouton « Afficher tous les résultats » ouvre la page Rechercher dans le document de la barre latérale : le nombre d’occurrences et le texte autour de chacune (jusqu’à 500 ; au-delà, elle vous invite à continuer à taper). Cliquez sur l’une d’elles, ou choisissez-la avec les flèches et appuyez sur Enter, pour y aller avec l’occurrence sélectionnée. Le bouton de fermeture de la page ramène la barre latérale à la page où elle était (ou la referme si elle était fermée) ; fermer la barre de recherche ferme aussi la page.

**Dans la sélection uniquement** : avec le bouton « Dans la sélection uniquement » activé dans la barre de recherche, le décompte, précédent/suivant, Remplacer et Remplacer tout n’agissent que dans le texte sélectionné au moment de l’activer (affiché avec un fond pâle ; il peut couvrir plusieurs paragraphes, éléments de liste et cellules de tableau), et la plage s’allonge ou se raccourcit avec le texte remplacé. Sélectionnez plusieurs lignes ou un passage plus long puis appuyez sur Ctrl+F ou Ctrl+H : il s’active tout seul (le mot de la zone de recherche ne change pas) ; sans sélection il ne s’active pas, et il se désactive à la fermeture de la barre de recherche. Remplacer tout est une seule modification dans les deux modes : un Ctrl+Z l’annule.

**Marques** : les endroits d’un long document où vous revenez peuvent être marqués, et des touches vous font passer de l’un à l’autre. Le curseur dans un paragraphe (un titre, un élément de liste ou un bloc de code aussi), appuyez sur **Ctrl+F2** : un petit ruban de signet apparaît dans la marge à côté du bloc ; appuyez de nouveau pour retirer la marque. **F2** va à la marque suivante et **Shift+F2** à la précédente, en revenant de la dernière à la première ; le curseur va à ce bloc et la page y défile. Les commandes se trouvent dans **Modifier → Marques**, avec **Effacer les marques de ce document**. En mode source, les marques s’affichent sur les numéros de ligne, et en mode lecture F2 et Shift+F2 permettent aussi de sauter de l’une à l’autre.

- Les marques ne sont pas écrites dans le fichier : le Markdown ne change pas du tout. Elles sont conservées dans les données de l’application sur cet ordinateur, selon le chemin du fichier, si bien qu’elles sont toujours là quand vous rouvrez le document. Le renommer ou le déplacer dans la barre latérale, ou **Enregistrer sous**, les emporte avec lui.
- Pendant que vous modifiez le texte, une marque reste avec son bloc (paragraphes ajoutés ou supprimés au-dessus, son propre texte modifié). Si le fichier a été modifié ailleurs, ses marques sont retrouvées grâce à leur texte à l’ouverture, et une marque dont le texte n’existe plus est abandonnée.
- Un nouveau document jamais enregistré peut aussi avoir des marques, conservées quand vous l’enregistrez ; mais passer à un autre onglet et revenir avant d’enregistrer les fait perdre.

Le menu **Paragraphe** permet aussi d’insérer des graphiques (Organigramme, Diagramme de séquence, Mermaid, Diagramme PlantUML, Graphique Vega), des notes de bas de page, une ligne horizontale, un en-tête YAML et plus encore.

**Blocs repliables (`<details>`)** : écrit comme le fait GitHub – `<details>`, une ligne `<summary>Titre</summary>`, une ligne vide, le Markdown qu’il contient, une ligne vide, `</details>` – un tel bloc s’affiche comme un bloc qui s’ouvre et se ferme, les listes, citations, codes, tableaux et images qu’il contient étant affichés et modifiés comme partout ailleurs.

- **Ouvrir et fermer** : cliquez sur son titre ou sur le triangle à sa gauche. Cela change son affichage, pas le fichier ; un bloc écrit `<details open>` s’affiche ouvert.
- **Le renommer** : double-cliquez sur le titre. Enter dans le titre ne crée pas de saut de ligne : elle ouvre le bloc et y place le curseur.
- **En créer un** : **Paragraphe > Bloc repliable** place le paragraphe où se trouve le curseur (ou ceux qui sont sélectionnés) dans un nouveau bloc, le curseur dans son titre vide pour que vous le nommiez ; ou tapez `<details>` sur une ligne vide et appuyez sur Enter. **Paragraphe > Bloc repliable** de nouveau à l’intérieur d’un bloc, ou Backspace au début de son titre, le défait, son contenu restant en place.
- **Le reste** : les flèches ne s’arrêtent que sur le titre d’un bloc fermé ; une recherche, le plan ou une annulation qui aboutit dans un bloc fermé l’ouvre ; le plan liste aussi les titres qui sont dans des blocs. Un bloc copié, ou copié depuis une page web (celle de GitHub), redevient un bloc une fois collé. Exporté en HTML, chacun garde l’état indiqué dans le fichier ; en PDF, en image et à l’impression, tous sont ouverts ; en Word (Pro), le titre est un paragraphe en gras suivi du contenu du bloc.
- Il est enregistré tel qu’il a été écrit : ouvert et enregistré de nouveau, le fichier est inchangé. Seule cette forme est reconnue ; un `<details>` avec d’autres attributs (une `class`, par exemple) ou sans ligne `</details>` à part s’affiche comme un bloc HTML, comme avant. Pour retrouver le comportement d’avant, désactivez **Paramètres > Éditeur > Blocs `<details>` repliables**.

Les diagrammes PlantUML ne sont dessinés que si vous activez **Paramètres → Éditeur → Dessiner les diagrammes PlantUML**, qui envoie la source du diagramme à plantuml.com pour qu’il soit dessiné. Indiquez l’adresse de votre propre serveur dans **Serveur PlantUML** en dessous, et la source des diagrammes reste chez vous.

Les diagrammes Mermaid sont dessinés par Pele : beaucoup plus vite (environ une milliseconde chacun), plus de types de diagrammes (agentflow et usecase, par exemple), et colorés selon le thème. Choisissez **Mermaid** dans **Paramètres → Éditeur → Dessiner les diagrammes Mermaid avec** pour que Mermaid les dessine, avec la mise en page de Mermaid lui-même. Les exports et le bouton de copie utilisent celui qui est choisi.

---

## 4. Images

### 4.1 Façons d’insérer une image

| Méthode | Comment |
|---|---|
| Coller une capture d’écran | Une image dans le presse-papiers (d’un outil de capture, de la commande « Copier l’image » d’un navigateur, etc.) : appuyez sur Ctrl+V |
| Coller un fichier image | Copiez le fichier image dans l’Explorateur de fichiers, puis appuyez sur Ctrl+V |
| La faire glisser | Faites glisser des fichiers image dans la fenêtre ; faites-en glisser plusieurs à la fois et chacun reçoit son propre paragraphe, dans l’ordre, et une seule annulation les retire tous |
| Menu | Format → Image (Ctrl+Shift+I) ; dans la boîte de dialogue « Modifier l'image », tapez un chemin ou cliquez sur « Parcourir... » (vous pouvez choisir plusieurs fichiers) |
| À la main | Tapez `![说明文字](路径)` |

Formats d’image pris en charge : `.png .jpg .jpeg .gif .svg .webp .jfif`.

### 4.2 Ce qui arrive à une image quand vous l’insérez

Ouvrez **Paramètres → Image → Action d'insertion d'image**. Les images se répartissent en trois catégories, et vous choisissez une action distincte pour chacune :

- **Image du presse-papiers** : les captures d’écran et autres ; pas les fichiers image copiés ni les images web
- **Image locale** : les fichiers image de votre ordinateur (collés, glissés ou choisis dans une boîte de dialogue)
- **Image web** : les adresses d’images commençant par `http(s)://`

| Action | Image du presse-papiers | Image locale | Image web |
|---|---|---|---|
| **Aucune action** (par défaut) | Enregistrée en PNG dans le « Dossier racine des images par défaut » ; le document reçoit un chemin absolu (`file:///...`) | Le document pointe vers le fichier d’origine | Le document pointe vers l’adresse web |
| **Copier vers le chemin** | Enregistrée en PNG dans le dossier que vous choisissez | Une copie va dans le dossier que vous choisissez | Téléchargée dans le dossier que vous choisissez |
| **Mettre l'image en ligne** | Mise en ligne sur votre hébergeur d’images ; le document reçoit l’adresse web | Mise en ligne ; le document reçoit l’adresse web | Téléchargée, puis mise en ligne ; le document reçoit l’adresse web |

Quand vous choisissez « Copier vers le chemin », un champ de dossier apparaît en dessous ; la valeur par défaut est `./images`. Un chemin relatif est relatif **au dossier qui contient le document**. Vous pouvez utiliser ces variables :

| Variable | Signification | Exemple (document `D:\笔记\周报.md`, date 2026-10-07) |
|---|---|---|
| `${filename}` | Nom du fichier du document sans l’extension | `周报` |
| `${filedir}` | Dossier qui contient le document | `D:\笔记` |
| `${year}` `${month}` `${day}` | L’année, le mois et le jour d’aujourd’hui | `2026` `10` `07` |

**Exemples :**

| Réglage du dossier | Les images vont dans | Écrit dans le document sous la forme |
|---|---|---|
| `./images` | `D:\笔记\images\` | `![](./images/截图.png)` |
| `./${filename}.assets` | `D:\笔记\周报.assets\` | `![](./周报.assets/截图.png)` |
| `./images/${year}-${month}` | `D:\笔记\images\2026-10\` | `![](./images/2026-10/截图.png)` |
| `D:\图库\${year}` | `D:\图库\2026\` | Chemin absolu |

`./${filename}.assets` suit la convention de Typora : un dossier d’images par document. Quand vous déplacez le document, déplacez le dossier avec lui.

**Autres paramètres liés** (même page) :

- **Dossier racine des images par défaut** : sert de base aux chemins relatifs tant que le document n’a pas encore été enregistré ; les images du presse-papiers y vont aussi quand leur action est « Aucune action ». La valeur par défaut est `Images\Typedown`.
- **Privilégier les chemins relatifs** : quand l’action pour les images locales est « Aucune action », les chemins absolus sont réécrits relativement au document. Pratique quand les images et les documents se trouvent dans un même dossier que vous déplacez d’un bloc ou que vous gardez dans Git.
- **Ajouter "./" avant un chemin relatif** : ajoute `./` devant les chemins relatifs du paramètre précédent.

> Les espaces d’un chemin sont écrites `%20` ; les caractères non ASCII, comme le chinois, sont conservés tels quels, par exemple `![](./images/我的%20截图.png)`.

### 4.3 Configurations recommandées

**Notes conservées localement ou dans un dossier synchronisé (OneDrive, Nutstore, etc.)** : les images voyagent avec le document.

- Image du presse-papiers : Copier vers le chemin, `./${filename}.assets`
- Image Locale : Copier vers le chemin, `./${filename}.assets`
- Image Web : Aucune action

**Blog ou publication en ligne** : mettez toutes les images sur un hébergeur d’images (voir la section 5).

- Choisissez « Mettre l'image en ligne » pour les trois catégories
- Ou écrivez avec la configuration ci-dessus et, avant de publier, utilisez **Fichier → Mettre en ligne les images locales** pour tout mettre en ligne d’un coup

### 4.4 Le menu contextuel d’une image

Clic droit sur une image → **Image** :

| Élément de menu | Ce qu’il fait |
|---|---|
| Enregistrer l'image sous... | Enregistre une copie ; le document reste tel quel |
| Copier et mettre à jour le lien... | La copie à l’endroit de votre choix, **et le document pointe désormais vers le nouvel emplacement** |
| Déplacer et mettre à jour le lien... | Comme ci-dessus, et supprime le fichier d’origine (images locales uniquement) |
| Mettre l'image en ligne | Choisissez une configuration de mise en ligne ; met en ligne cette image et remplace son adresse par l’adresse web |
| Ouvrir l'emplacement de l'image | Ouvre le dossier de l’image dans l’Explorateur de fichiers (images locales uniquement) |
| Supprimer le fichier image... | Supprime le fichier image et retire l’image du document (images locales uniquement) |

En mode lecture, seuls **Enregistrer l'image sous** et **Ouvrir l'emplacement de l'image** sont disponibles ; les éléments qui modifient le document ou les fichiers ne le sont pas.

Un clic sur une image affiche une barre d’outils flottante : Modifier, Inline / Aligner à gauche / Centrer / Aligner à droite, Zoom (25 %–200 %) et Supprimer. L’alignement et le zoom écrivent l’image sous forme de balise `<img>`. Une image sélectionnée peut aussi être redimensionnée librement en faisant glisser le petit carré de son coin inférieur droit (ses proportions sont conservées, et c’est écrit comme le même zoom).

---

## 5. Mise en ligne des images

### 5.1 Configuration en trois étapes

1. **Paramètres → Image → Configurations de mise en ligne d'images → Ajouter** : donnez-lui un nom et choisissez une méthode de mise en ligne
2. Remplissez les paramètres sur la page de configuration, puis cliquez sur **Tester la mise en ligne → Sélectionner un fichier** et choisissez une image pour essayer. En cas de succès, l’adresse mise en ligne s’affiche. (Quand l’interrupteur « Activer » en haut de la page de configuration est désactivé, la configuration n’apparaît pas dans les menus de mise en ligne)
3. De retour dans **Paramètres → Image**, choisissez cette configuration sous **Mettre en ligne avec**

Désormais :

- Les images dont l’action d’insertion est « Mettre l'image en ligne » sont mises en ligne dès que vous les insérez
- **Fichier → Mettre en ligne les images locales** met en ligne d’un coup toutes les images locales du document en cours
- Clic droit sur une image → Image → Mettre l'image en ligne ne met en ligne que celle-ci

Trois méthodes de mise en ligne sont disponibles aujourd’hui : **S3 / R2 / OSS / COS** (stockage objet compatible S3), **WebDAV** (un NAS, Nextcloud, etc.) et **PowerShell** (votre propre script, qui peut dialoguer avec n’importe quel hébergeur d’images). S3 et WebDAV peuvent utiliser un compte enregistré dans **Paramètres → Stockage cloud** : le même compte sert à la mise en ligne des images et à Envoyer au téléphone, et son mot de passe ou ses clés sont conservés chiffrés sur ce PC, lisibles uniquement par votre compte Windows.

### 5.2 S3 / R2 / OSS / COS

Pour le stockage objet doté d’une API S3 : Cloudflare R2, Amazon S3, Alibaba Cloud OSS, Tencent Cloud COS, MinIO, etc.

**Stockage cloud**, en haut de la page de configuration, choisit le compte utilisé par cette mise en ligne :

- Une connexion S3 enregistrée dans **Paramètres → Stockage cloud** : l’Endpoint, la Region, les clés d’accès et le réglage des adresses de type chemin sont ceux de la connexion ; la page ne demande que **Bucket**, **Dossier dans le bucket** et **URL publique**
- « Les paramètres propres à cette mise en ligne (ci-dessous) » : remplissez tous les champs ci-dessous, comme avant
- **Ajouter un stockage cloud…** ouvre **Paramètres → Stockage cloud** ; une fois un stockage ajouté, cliquez sur **Retour à la mise en ligne d’images** en haut de cette page, et la connexion ajoutée est sélectionnée

Au premier démarrage d’une version dotée du stockage cloud, chaque configuration de mise en ligne S3 entièrement remplie devient une connexion enregistrée (nommée comme la configuration, sa clé secrète conservée sur ce PC, chiffrée pour votre compte Windows) et l’utilise désormais ; ses propres champs sont conservés, si bien qu’en revenant à une version plus ancienne la mise en ligne fonctionne toujours. Quand le même compte est déjà enregistré, c’est celui-là qui est utilisé plutôt qu’un second. Une configuration dont l’Endpoint est une simple adresse `http://` sur Internet (ni https, ni réseau local) n’est pas convertie et garde ses propres champs.

| Champ | Description |
|---|---|
| Endpoint | Adresse du service ; `https://` est ajouté si vous l’omettez |
| Region | Région ; vide signifie `us-east-1` ; pour R2, saisissez `auto` |
| Bucket | Nom du bucket |
| Access Key ID / Secret Access Key | Clés d’accès. La clé secrète est stockée chiffrée avec votre compte Windows, jamais en clair |
| Adresses de type chemin | À activer pour MinIO et certains fournisseurs |
| Dossier dans le bucket | Par exemple `images/${year}/${month}` ; mêmes variables qu’en 4.2 ; vide place les fichiers à la racine du bucket |
| URL publique | Le domaine par lequel on voit les images, par exemple `https://img.example.com` ; vide utilise l’adresse de l’Endpoint |

Les fichiers mis en ligne sont nommés `原文件名-8位哈希.扩展名` (nom d’origine, hachage de 8 caractères, extension), par exemple `截图-3fa2c91b.png` ; une capture d’écran collée est nommée `image-哈希.png` (`image-` suivi du hachage). La même image reçoit toujours le même nom, si bien qu’elle n’est jamais mise en ligne en plusieurs exemplaires.

**Exemple : Cloudflare R2**

| Champ | Valeur |
|---|---|
| Endpoint | `https://<账户ID>.r2.cloudflarestorage.com` |
| Region | `auto` |
| Bucket | `blog-images` |
| Access Key ID / Secret | Créez-les dans R2 → Manage R2 API Tokens, avec l’autorisation « Object Read & Write » |
| Dossier dans le bucket | `images/${year}/${month}` |
| URL publique | Le domaine personnalisé associé au bucket, ou `https://pub-xxxx.r2.dev` après avoir activé l’accès public |

Après l’insertion de `截图.png`, le document contient :
`![截图](https://img.example.com/images/2026/10/截图-3fa2c91b.png)`

**Exemple : Tencent Cloud COS**

| Champ | Valeur |
|---|---|
| Endpoint | `https://cos.ap-guangzhou.myqcloud.com` (utilisez la région du bucket) |
| Region | `ap-guangzhou` |
| Bucket | Le nom complet du bucket, par exemple `blog-1250000000` |
| URL publique | Le domaine CDN associé, ou `https://blog-1250000000.cos.ap-guangzhou.myqcloud.com` |

**Exemple : MinIO (auto-hébergé)**

| Champ | Valeur |
|---|---|
| Endpoint | `http://192.168.1.10:9000` |
| Region | Laisser vide |
| Adresses de type chemin | Activé |
| URL publique | Laisser vide, ou le domaine de votre proxy inverse |

> Le bucket doit autoriser la lecture publique, sinon les autres ne verront pas les images de votre document. Pour le format exact de l’Endpoint et de la Region, suivez la documentation de compatibilité S3 de votre fournisseur.

### 5.3 WebDAV

Place les images sur une connexion WebDAV enregistrée dans **Paramètres → Stockage cloud** (un Synology ou un autre NAS, Nextcloud, Jianguoyun, etc.).

| Champ | Description |
|---|---|
| Stockage cloud | Une connexion WebDAV enregistrée ; s’il n’y en a pas encore, cliquez sur **Ajouter un stockage cloud…**, ajoutez-en une, puis cliquez sur **Retour à la mise en ligne d’images** |
| Dossier des images | Le dossier sous l’adresse de la connexion, par exemple `images/${year}/${month}` ; mêmes variables qu’en 4.2 ; les dossiers manquants sont créés |
| URL publique | **Obligatoire.** Une adresse où ces fichiers peuvent être lus sans connexion, par exemple `https://img.example.com/` |

**Pourquoi l’URL publique est obligatoire** : WebDAV demande un nom d’utilisateur et un mot de passe pour lire un fichier, mais l’éditeur, vos autres appareils et vos lecteurs ouvrent les images sans votre mot de passe WebDAV ; une image liée à l’adresse WebDAV ne s’afficherait donc pas (et Typedown n’écrit jamais le mot de passe dans le document). Indiquez une adresse qui sert les mêmes fichiers sans connexion, comme un site Web Station sur le NAS pointant vers le même dossier, ou un proxy inverse qui autorise la lecture anonyme (chaque fichier doit s’ouvrir à l’adresse + dossier + nom de fichier ; un lien de partage avec jeton, comme ceux de Nextcloud, ne convient pas). Le lien dans le document est **URL publique + dossier des images + nom de fichier** ; l’URL publique correspond à l’adresse de la connexion elle-même (pas au dossier des images).

**Exemple** : adresse de la connexion `https://nas.example.com:5006/photo/`, dossier des images `blog/${year}`, URL publique `https://img.example.com/` (un site web dont la racine est le dossier partagé photo du NAS). Après l’insertion de `截图.png`, le fichier se trouve à `https://nas.example.com:5006/photo/blog/2026/截图-3fa2c91b.png` et le document contient `![截图](https://img.example.com/blog/2026/截图-3fa2c91b.png)`.

Les fichiers sont nommés comme sur S3 (nom d’origine, hachage de 8 caractères, extension). Quand le serveur répond 503 ou 429 (trop de requêtes, comme la limite de Jianguoyun pour les comptes gratuits), le message l’indique avec le temps d’attente, et aucune requête ne lui est envoyée d’ici là.

### 5.4 Script PowerShell

Le script définit une fonction `Upload-Image`. Typedown l’appelle pour chaque image qu’il met en ligne, en lui passant le chemin complet de l’image ; **la dernière ligne produite par la fonction** est l’adresse de l’image.

```powershell
# Upload file and return URL
function Upload-Image($FilePath)
{
    return $FilePath
}
```

À savoir :

- Il s’exécute dans Windows PowerShell 5.1 (`powershell.exe`), fourni avec Windows, et non dans PowerShell 7
- Chaque image dispose de 60 secondes au maximum ; un dépassement compte comme un échec
- Seule la dernière ligne non vide de la sortie est prise comme adresse ; tout ce qui est affiché avant est ignoré
- Pour signaler une erreur, faites lever une exception au script (`throw "..."`) ; le message apparaît dans la boîte de dialogue d’erreur
- Utilisez **Importer à partir d'un fichier / Enregistrer dans un fichier** pour gérer le script

**Exemple 1 : PicGo en ligne de commande**

Installez d’abord [Node.js](https://nodejs.org/), puis exécutez `npm install picgo -g` pour installer la version en ligne de commande de PicGo (PicGo-Core), et configurez votre hébergeur d’images avec `picgo set uploader`. L’**application de bureau** PicGo ne comprend pas la commande `picgo` ; cet exemple ne fonctionne donc pas tel quel avec elle.

```powershell
function Upload-Image($FilePath)
{
    $out = picgo upload "$FilePath" 2>&1 | Out-String
    $url = ($out -split "`r?`n" | Where-Object { $_ -match '^https?://' } | Select-Object -Last 1)
    if (-not $url) { throw "PicGo 没有返回网址：$out" }
    $url.Trim()
}
```

**Exemple 2 : l’API HTTP d’un hébergeur d’images auto-hébergé** (ici une API qui renvoie le JSON `{"url": "..."}`)

`curl.exe` est fourni avec Windows 10 (1803 et ultérieur) et Windows 11 ; rien à installer. Notez qu’il faut écrire `curl.exe` : dans PowerShell, `curl` seul est une autre commande. Remplacez `YOUR_TOKEN` par le jeton que vous a donné votre hébergeur d’images.

```powershell
function Upload-Image($FilePath)
{
    $json = curl.exe -sS -F "file=@$FilePath" -H "Authorization: Bearer YOUR_TOKEN" https://img.example.com/api/upload
    if ($LASTEXITCODE -ne 0) { throw "curl 上传失败（退出码 $LASTEXITCODE）" }
    $result = $json | ConvertFrom-Json
    if (-not $result.url) { throw "接口没有返回网址：$json" }
    $result.url
}
```

**Exemple 3 : copier dans le dossier d’un site web ou dans un dossier synchronisé**

N’utilise que des commandes PowerShell intégrées ; rien à installer.

```powershell
function Upload-Image($FilePath)
{
    $month = Get-Date -Format yyyy-MM
    $dir = "D:\site\static\img\$month"
    New-Item -ItemType Directory -Force $dir | Out-Null
    $name = [IO.Path]::GetFileName($FilePath)
    Copy-Item -LiteralPath $FilePath -Destination $dir -Force
    "https://example.com/img/$month/" + [Uri]::EscapeDataString($name)
}
```

**Exemple 4 : rclone (fonctionne avec des dizaines de services de stockage en ligne)**

Téléchargez d’abord rclone depuis [rclone.org](https://rclone.org/downloads/), placez-le dans votre PATH et utilisez `rclone config` pour configurer un remote nommé `myremote`.

```powershell
function Upload-Image($FilePath)
{
    $name = [IO.Path]::GetFileName($FilePath)
    rclone copyto "$FilePath" "myremote:images/$name" 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "rclone 上传失败" }
    "https://img.example.com/images/$name"
}
```

### 5.5 Fichier → Mettre en ligne les images locales

Met en ligne toutes les **images locales** du document en cours et remplace leur adresse dans le document par l’adresse web :

- Couvre `![](...)`, les images de style référence et `<img src="...">` ; les adresses web, les images `data:` et tout ce qui se trouve dans des blocs de code sont laissés tels quels
- Un fichier qui apparaît plusieurs fois dans le document n’est mis en ligne qu’une fois
- Le remplacement se fait en une seule étape : **une seule annulation (Ctrl+Z) rétablit tous les chemins locaux**
- Les images dont la mise en ligne échoue restent telles quelles, et les raisons sont listées à la fin

**Historique des mises en ligne** : une image déjà mise en ligne avec la même configuration ne l’est pas de nouveau ; son adresse précédente est utilisée. Si vous supprimez des fichiers sur votre hébergeur d’images, allez dans **Paramètres → Image → Historique des mises en ligne** et cliquez sur « Effacer » pour qu’ils soient de nouveau mis en ligne la prochaine fois.

Quand vous utilisez **Partager sur HedgeDoc** pour un document qui contient des images locales, Typedown demande d’abord s’il faut les mettre en ligne : les lecteurs de la note ne peuvent pas voir les fichiers de votre ordinateur.

---

## 6. Thèmes

Changez de thème dans **Affichage → Thème** : Clair, Sombre, Noir (OLED), ainsi que plusieurs palettes de couleurs intégrées (Sepia, Solarized Light, Solarized Dark, Nord, Dracula, Gruvbox Dark).

**Thèmes personnalisés** :

- **Affichage → Thème → Thème personnalisé…** ouvre le concepteur de thèmes ; réglez les couleurs et exportez le CSS
- Placez le fichier CSS dans le dossier des thèmes (pour les versions avec programme d’installation et portable, il s’agit de `文档\Typedown\themes\`, c’est-à-dire `Documents\Typedown\themes\` ; la version du Store le garde dans ses données d’application, sous `LocalState\themes\` ; **Paramètres → Apparence → Ouvrir le dossier des thèmes** l’ouvre directement), puis cliquez sur **Affichage → Thème → Recharger les thèmes** et le nouveau thème apparaît dans le menu
- La couleur d’accentuation définie dans un thème sert aussi aux marques de sélection du plan et de l’arborescence des fichiers, ainsi qu’aux interrupteurs, boutons et cases à cocher des paramètres et des boîtes de dialogue ; un thème qui n’en définit pas utilise la couleur d’accentuation de Windows

---

## 7. Exporter, imprimer et partager

- **Fichier → Exporter** : HTML, PDF (avec signets), texte brut. Les formats et options d’export se règlent dans **Paramètres → Exporter**. Une fois l’export terminé, la fenêtre indique où il a été enregistré, avec **Ouvrir** et **Ouvrir l'emplacement du fichier** ; **Paramètres → Exporter → Après l'exportation** peut ouvrir à la place le fichier ou son dossier
- **Fichier → Imprimer** : Alt+Shift+P
- **Fichier → Partager sur HedgeDoc…** : publie le document sur un serveur HedgeDoc et vous donne un lien

### 7.1 Envoyer au téléphone

Lisez sur votre téléphone le document que vous modifiez : sur le PC, choisissez **Fichier → Exporter → Envoyer au téléphone** (ou l’icône du téléphone dans la barre d’état), et l’application Typeleaf Markdown du téléphone le reçoit. Les formules et les diagrammes sont mis en page sur le PC avant l’envoi ; le téléphone les affiche donc hors ligne.

- **Plusieurs à la fois** : faites glisser des documents depuis l’Explorateur de fichiers ou la barre latérale sur la zone d’édition et déposez-les sur la bande **Envoyer au téléphone** en bas de celle-ci, ou sélectionnez-en plusieurs dans la barre latérale et, d’un clic droit, choisissez **Envoyer n documents au téléphone…**. Une carte demande d’abord confirmation ; ils sont ensuite envoyés un par un en arrière-plan.
- **Ajouter un téléphone** : **Fichier → Exporter → Lecture sur téléphone…** affiche un code QR ; scannez-le avec l’application du téléphone. Si le téléphone ne parvient pas à le scanner, choisissez **Impossible de scanner ? Utiliser un code d’association** et tapez les 8 lettres sur le téléphone. Le code QR se masque au bout d’une minute environ et ne fonctionne qu’une fois, pendant 10 minutes.
- **Chiffrement** : les documents sont chiffrés sur le PC et transitent par le relais Typeleaf, qui ne détient jamais que le texte chiffré et le supprime dès que tous les téléphones l’ont reçu, au bout de 15 jours au plus.
- **Avant le premier envoi** : le relais est géré par Typeleaf (une version de cette application publiée dans le Microsoft Store) et il est gratuit dans ses limites, mais ni sa disponibilité ni sa fiabilité ne sont garanties ; vous pouvez aussi envoyer par votre propre stockage WebDAV ou S3 (sans les quotas du relais) : dans **Lecture sur téléphone…**, sous « Où vont les documents », cliquez sur **Modifier…**. La première fois, l’application le signale et ne se connecte qu’une fois que vous avez choisi **Activer**.
- **Plusieurs versions sur un même PC** (Typedown et Typeleaf, ou celle du programme d’installation et celle du Store) : chacune a sa propre boîte de réception et ses propres associations, indépendantes des autres ; le même téléphone peut ajouter chacune d’elles et les liste comme des PC différents.
- **Désactiver la fonction** : désactiver **Paramètres → Exporter → Envoyer au téléphone** masque toutes les entrées (les menus, les menus de l’onglet et des fichiers, l’icône de la barre d’état) ; rien n’est alors envoyé au relais.
- **Retirer un téléphone** : choisissez **Retirer** à côté de lui dans **Lecture sur téléphone…**. La clé change alors : un téléphone retiré ne peut plus lire ce qui est envoyé ensuite.

Installer l’application du téléphone, fonctionnement de l’envoi et de la réception, limites et dépannage : [guide d’Envoyer au téléphone](user-guide.phone.fr.md).

---

## 8. Dossiers distants (WebDAV / S3)

Parcourez, ouvrez et enregistrez les fichiers Markdown d’un NAS, de Jianguoyun, de Nextcloud ou d’un stockage compatible S3 (R2, OSS, COS, MinIO et d’autres) directement dans la barre latérale.

### 8.1 Ajouter un dossier distant

1. Cliquez sur la flèche à côté du nom du dossier en haut de la barre latérale et choisissez **Ajouter un dossier distant…**.
2. Aucune connexion enregistrée ? La boîte de dialogue ne propose que **Nouvelle connexion…** : saisissez l’adresse du serveur, le nom d’utilisateur et le mot de passe, choisissez **Tester la connexion**, puis **Enregistrer** ; vous revenez à la boîte de dialogue avec cette connexion choisie.
3. Choisissez la connexion (et, pour S3, le bucket) et cliquez sur un dossier pour y entrer ; **Ajouter** utilise le dossier affiché au-dessus de la liste. Vérifiez le nom que la barre latérale affichera, puis choisissez **Ajouter**. L’ajout vérifie si le serveur peut empêcher deux appareils d’écraser mutuellement leurs modifications.
4. Le dossier s’ouvre dans la barre latérale.

Quand quelque chose bloque, le message propose le bouton qui permet d’y remédier : **Modifier la connexion…** (un mot de passe erroné, une adresse erronée) ou **Réessayer** (le serveur n’a pas répondu). Un dossier lisible mais pas modifiable peut tout de même être ajouté : le bouton devient **Ajouter en lecture seule**. Dans **Paramètres → Stockage cloud**, chaque connexion propose aussi **Ajouter un dossier à la barre latérale…**.

Le dossier figure ensuite dans ce menu avec les dossiers récents : un clic y place la barre latérale ; un clic droit permet de le **Retirer de la liste** (les fichiers sur le serveur ne sont pas touchés). **Paramètres → Stockage cloud** liste aussi les dossiers distants sous chaque connexion.

### 8.2 Parcourir

- Un dossier est listé quand vous l’ouvrez, un niveau à la fois ; « Chargement… » ne s’affiche que si cela prend plus d’une seconde, et fermer le dossier arrête le listage.
- Rien ne s’actualise à intervalles réguliers : le bouton d’actualisation en haut de la barre latérale, ou F5, liste de nouveau les niveaux ouverts ; quand la fenêtre revient au premier plan, les niveaux qui n’ont pas été listés depuis plus de 2 minutes le sont de nouveau.
- Un niveau de plus de 1 000 éléments en affiche d’abord 1 000 ; **Afficher … de plus**, à la fin, affiche le reste.
- Quand le serveur est injoignable, la dernière liste reste affichée et indique quand elle a été faite ; cliquez sur cette ligne pour réessayer. Après un redémarrage sans réseau, vous voyez toujours la dernière liste et pouvez ouvrir les fichiers déjà téléchargés.

### 8.3 Ouvrir et enregistrer

- Cliquez ou double-cliquez pour ouvrir, comme pour les fichiers locaux. Le fichier est téléchargé dans une copie de travail sur ce PC ; les images que le document désigne par un chemin relatif sont téléchargées avec lui.
- Un enregistrement va toujours d’abord sur ce PC, puis est envoyé en arrière-plan : **Ctrl+S** l’envoie aussitôt ; avec l’enregistrement automatique, l’envoi a lieu 3 secondes après que vous avez cessé de taper, et au plus toutes les 30 secondes pour un même document. Vous continuez à modifier pendant l’envoi ; rien n’attend le réseau.
- Un petit badge en forme de nuage devant le nom d’un onglet signale un document distant (le bouton de dossier de la barre latérale l’affiche aussi) ; ↑ signale un envoi en attente ou en cours, ! quelque chose qui demande votre intervention. La barre d’état indique « Enregistré sur X · heure », « Enregistré sur ce PC, en attente d’envoi (raison) », etc. ; cliquez dessus pour réessayer.
- Quand le serveur est injoignable, le texte reste sur ce PC et est envoyé plus tard de lui-même ; quitter l’application attend au plus 5 secondes de plus, et ce qui reste est envoyé au démarrage suivant.
- Quand quelqu’un d’autre (ou un autre appareil) a modifié le fichier sur le serveur, la question vous est posée : **Garder la mienne** ou **Recharger** ; la version non conservée va dans le dossier Kept, et après Recharger, Ctrl+Z fait revenir vos modifications. Si vous n’avez rien modifié, une version plus récente sur le serveur est chargée d’elle-même ; si **Recharger automatiquement en cas de modification externe** est désactivé dans les Paramètres, une notification l’indique et propose **Recharger**.
- **Fichier → Enregistrer à distance sous…** enregistre le document actuel dans un dossier distant (s’il n’y en a encore aucun, il propose d’abord **Ajouter un dossier distant…**).

### 8.4 Fichiers et recherche

- Un clic droit sur un dossier distant propose Nouveau fichier, Nouveau dossier, Renommer et Supprimer (supprimé sur le serveur, pas dans la Corbeille ; la copie sur ce PC est d’abord conservée dans Kept). Un fichier propose aussi **Télécharger une copie…** et **Copier l'adresse distante** (sans mot de passe).
- Faire glisser un fichier distant sur un autre dossier du même emplacement le déplace ; faire glisser des fichiers depuis l’Explorateur sur un dossier distant en envoie des copies, en demandant quoi faire d’un nom déjà présent (Remplacer, Conserver les deux ou Ignorer).
- La recherche de la barre latérale fonctionne aussi dans les dossiers distants : les noms de fichiers sont cherchés dans les dossiers pas encore ouverts (200 dossiers au plus, et vous pouvez l’arrêter) ; le contenu n’est cherché que dans les fichiers déjà téléchargés, jusqu’à ce que vous choisissiez **Rechercher dans le contenu de tout le dossier distant…**, qui télécharge le reste pour y chercher et, s’il y en a beaucoup, vous indique d’abord à peu près combien.
- **Ouverture rapide** (Ctrl+P) dans un dossier distant propose ses fichiers des dossiers déjà ouverts, sans interroger à nouveau le serveur.

---

## 9. FAQ

**Les images ne s’affichent pas**

- Images locales : vérifiez que le chemin est correct par rapport au dossier du document ; tant que le document n’a pas été enregistré, les chemins relatifs partent du « Dossier racine des images par défaut »
- Images web : vérifiez que l’adresse s’ouvre dans un navigateur

**La mise en ligne des images échoue**

- Essayez d’abord **Tester la mise en ligne** sur la page de configuration et lisez le message d’erreur
- Vérifiez que l’interrupteur « Activer » de la configuration est activé et qu’elle est sélectionnée sous **Paramètres → Image → Mettre en ligne avec**
- S3 : vérifiez l’Endpoint, la Region, les autorisations des clés et le réglage de lecture publique du bucket ; avec une connexion enregistrée, utilisez **Modifier → Tester la connexion** dans **Paramètres → Stockage cloud**
- WebDAV : quand le message indique que le dossier est introuvable, vérifiez que l’adresse de la connexion se termine par le nom du dossier partagé et `/` (par exemple `https://nas:5006/share/`) ; quand le serveur refuse les requêtes pour l’instant, réessayez après le délai indiqué
- Quand le message indique que le stockage cloud utilisé par cette mise en ligne n’est plus enregistré : la connexion a été retirée dans **Paramètres → Stockage cloud** ; choisissez-en une autre dans la configuration de mise en ligne
- PowerShell : vérifiez que la dernière sortie du script est l’adresse ; vous pouvez d’abord exécuter `Upload-Image 'C:\某张图片.png'` à la main dans une fenêtre PowerShell et regarder la sortie

**Les longs documents s’ouvrent lentement ou s’affichent mal**

- Un long document est affiché progressivement : il s’ouvre là où vous l’aviez laissé, et le reste est rendu en arrière-plan. Si quelque chose s’affiche mal pendant l’ouverture, désactivez **Paramètres → Éditeur → Afficher progressivement les longs documents** pour tout afficher d’un coup
- **Prévoir la mise en page des longs documents (expérimental)** (même page) : la barre de défilement et les sauts depuis le plan sont plus précis dans les longs documents

**Signaler un problème**

Utilisez les éléments de commentaires du menu **Aide** (également sous le bouton **Envoyer des commentaires** dans **Paramètres → À propos**). Indiquez le numéro de version et les étapes pour reproduire le problème : la version figure sur la page **Paramètres → À propos** ; cliquez sur **Ouvrir le dossier des journaux** sur cette page et joignez-y le fichier `debug.log`. Le journal reste sur votre ordinateur et n’est jamais envoyé automatiquement.
