# Guide d’Envoyer au téléphone

Typedown peut envoyer le document Markdown que vous modifiez à votre téléphone pour le lire. Le PC se charge de la mise en page (formules, Mermaid et autres diagrammes, coloration du code) et le téléphone n’affiche que le résultat : ce que vous y lisez correspond donc à un export depuis le PC, et fonctionne hors ligne une fois reçu. L’application du téléphone sert uniquement à lire ; elle ne modifie rien.

L’application du téléphone n’existe pour l’instant qu’en anglais et en chinois ; ses boutons sont donc indiqués ici en anglais.

## Préparation

1. Installez l’application **Typeleaf Markdown** sur le téléphone (Android 8.0 ou ultérieur). Où l’obtenir (Google Play ou l’APK directement) : https://typeleaf.uk/phone
2. Sur le PC, ouvrez Typedown et choisissez **Fichier → Exporter → Lecture sur téléphone…**. Si aucun téléphone n’a encore été ajouté, la fenêtre passe directement à **Ajouter un téléphone** et affiche un code QR (un petit code en dessous ouvre seulement la page de téléchargement de l’application ; il ne sert pas à l’association). Si des téléphones ont déjà été ajoutés, elle les liste d’abord ; **Ajouter un téléphone** affiche le code QR.
3. Dans l’application du téléphone, choisissez **Scan pairing code** (Scanner le code d’association) et scannez le code QR du PC. Quand le téléphone indique que le PC est ajouté et que la fenêtre du PC montre qu’un téléphone a été ajouté, tout est prêt.

Le code QR est la clé de la boîte de réception de ce PC : il se masque au bout d’une minute environ (**Afficher un nouveau code QR** en affiche un autre) et ne fonctionne qu’une fois, pendant 10 minutes. N’en faites pas de capture d’écran et ne l’envoyez à personne. Le code QR et le code d’association s’affichent l’un ou l’autre, le lien en dessous permet de passer de l’un à l’autre ; **Annuler** revient à la liste des téléphones.

### Si le téléphone ne parvient pas à scanner le code

- **Code d’association** : dans la fenêtre **Lecture sur téléphone…** du PC, choisissez **Impossible de scanner ? Utiliser un code d’association** ; 8 lettres (par exemple `KQPM-TXRD`) remplacent alors le code QR (**Utiliser plutôt le code QR** permet de revenir). Sur le téléphone, choisissez **Enter pairing code** (Saisir un code d’association) et tapez-les (majuscules ou minuscules, le tiret est facultatif). Un code d’association ne fonctionne qu’une fois, pendant 10 minutes ; une seule erreur de saisie le rend inutilisable, et il faut en obtenir un nouveau sur le PC. Gardez la fenêtre du PC ouverte pendant l’association.
- **Paste pairing text** (Coller le texte d’association) : le texte du code QR peut aussi parvenir au téléphone par un autre moyen et être collé avec **Paste pairing text**.

Un PC peut ajouter plusieurs téléphones et un téléphone plusieurs PC (jusqu’à 8 appareils par boîte de réception, PC compris). Le crayon à côté d’un téléphone dans la liste permet de lui donner un nom (conservé sur ce PC uniquement).

### Envoyer par votre propre stockage cloud

Au lieu du relais par défaut, vous pouvez utiliser votre propre stockage WebDAV (Nextcloud, un NAS, Jianguoyun…) ou compatible S3 (Cloudflare R2, MinIO, Aliyun OSS, Tencent COS…) :

1. Dans **Paramètres → Stockage cloud**, choisissez **Ajouter un stockage cloud…**, indiquez un nom, l’adresse, le nom d’utilisateur et le mot de passe (pour S3 : le point de terminaison, la région et la clé d’accès), choisissez **Tester la connexion**, puis **Enregistrer**. Les mots de passe et les clés sont conservés sur ce PC, chiffrés pour votre compte Windows ; retirer une connexion de cette page ne supprime rien sur le stockage.
2. Dans **Lecture sur téléphone…**, choisissez **Modifier…** en haut, sélectionnez ce stockage sous **Où vont les documents**, indiquez le dossier de la boîte de réception des téléphones (pour S3, le compartiment aussi) – il est recommandé de donner aux téléphones d’autres identifiants – puis choisissez **Enregistrer et utiliser**. Si aucun stockage n’a encore été ajouté, **Ajouter un stockage cloud…** ouvre la page des paramètres, et **Retour à la lecture sur téléphone** permet de continuer une fois qu’il est ajouté.
3. Pour ajouter un téléphone, choisissez d’abord une phrase secrète pour le code QR (6 caractères ou plus), puis **Afficher le code QR** ; après le scan, tapez la même phrase secrète sur le téléphone. Le code est dense : si le téléphone n’arrive pas à le lire, **Agrandir** (ou un clic sur le code) l’affiche dans toute la fenêtre ; un clic n’importe où ou Échap le referme.

Certains services limitent les requêtes (les comptes gratuits Jianguoyun, environ 600 en 30 minutes) et, au-delà, répondent 503 pendant un moment. Le PC cherche un nouveau téléphone toutes les 5 secondes, uniquement pendant qu’un code QR ou un code d’association est affiché ; s’il reçoit un 503, il s’arrête, en indique la raison en haut de la fenêtre, et quelques minutes plus tard cela fonctionne de nouveau.

## Envoi

- Le document ouvert, choisissez **Fichier → Exporter → Envoyer au téléphone**, ou l’icône du téléphone dans la barre d’état (elle devient un anneau pendant l’envoi). Une carte en haut à droite indique l’envoi en cours, puis affiche le résultat.
- Envoyer de nouveau le même document le met à jour sur le téléphone, qui conserve la version précédente (**Previous version** (Version précédente) dans le menu du document).
- **Images** : les images situées à côté du document et ailleurs sur ce PC sont envoyées avec lui (8 Mo maximum chacune, environ 9 Mo au total ; celles qui dépassent sont laissées de côté et le résultat le signale). Les images web ne sont pas incluses, et le téléphone ne les charge que si vous choisissez **Load web pictures** (Charger les images web) dans le menu du lecteur.
- **Un nouveau document non enregistré** peut aussi être envoyé ; le renvoyer tant qu’il reste ouvert met à jour le même document.

### Plusieurs à la fois

- **Glisser sur la zone d’édition** : faites glisser un ou plusieurs fichiers Markdown ou texte (ou un dossier : les fichiers qu’il contient directement) depuis l’Explorateur de fichiers ou la barre latérale sur la zone d’édition. Deux zones y apparaissent, **Ouvrir** et une bande **Envoyer au téléphone** tout en bas ; celle qui est sous le pointeur s’éclaire. Déposés sur **Envoyer au téléphone**, les fichiers passent d’abord par une carte, jamais directement au téléphone ; déposés sur **Ouvrir**, ils s’ouvrent comme avant.
- **Plusieurs dans la barre latérale** : Ctrl+clic sélectionne des fichiers un par un, Shift+clic toute une plage ; faites un clic droit sur l’un d’eux et choisissez **Envoyer n documents au téléphone…**.
- **La carte** : chaque document avec son nom et sa taille. Chacun est d’abord vérifié (mis en page, images incluses), et Envoyer est prêt quand tous le sont ; un document qui ne peut pas partir est grisé, avec la raison (trop volumineux, illisible, au-delà de la taille maximale par document ou du nombre du jour). Par le relais, elle indique aussi combien d’entre eux peuvent être envoyés. Un document aux modifications non enregistrées part tel qu’il est dans l’éditeur. Avec deux téléphones ou plus, cochez ceux auxquels envoyer. Choisissez **Envoyer (n)**.
- **Pendant l’envoi** : les documents sont mis en page et envoyés en arrière-plan, un par un, sans changer d’onglet, et vous continuez à modifier. La barre d’état affiche « Envoi 2/5 » à côté de l’icône du téléphone, avec un bouton pour arrêter. À la fin, une notification liste chaque résultat ; **Réessayer les envois restants (n)** envoie le reste. Fermer la dernière fenêtre pendant l’envoi demande d’abord : continuer l’envoi, ou arrêter et fermer.
- Jusqu’à 20 à la fois : au-delà de 20 déposés, aucun n’est envoyé ; déposez-les donc par petits groupes. Les fichiers qui ne sont ni Markdown ni texte sont ignorés.

## Réception et lecture sur le téléphone

- **Réception** : le téléphone vérifie s’il y a de nouveaux documents quand vous ouvrez l’application ou y revenez, et quand vous tirez la liste vers le bas.
- **La liste** : les plus récents d’abord, les favoris en haut ; recherche dans les titres, les PC, les noms de fichiers et le texte ; balayez vers la gauche pour supprimer (avec **Undo** (Annuler)) ; le menu de chaque document propose **Favourite** (Favori), **Previous version** (Version précédente), **Share Markdown** (Partager le Markdown) et **Delete** (Supprimer).
- **Lecture** : la barre s’efface quand vous descendez dans le texte et revient quand vous remontez ou touchez le texte ; elle contient la table des matières et un menu. Les réglages de lecture définissent la taille du texte, l’interligne et le thème (système, clair, sombre, sépia). Touchez une image pour l’afficher en plein écran et pincez pour zoomer ; les liens web s’ouvrent dans le navigateur du téléphone. Un document s’ouvre là où vous l’aviez laissé.

## Confidentialité et sécurité

- Les documents sont chiffrés sur le PC avec une clé générée aléatoirement (AES-256-GCM) et transitent par le relais Typeleaf, qui ne conserve que le texte chiffré et ne peut pas le lire ; aucun compte n’est à créer.
- Le relais supprime le contenu chiffré dès que tous les téléphones associés en ont confirmé la réception. Avec le quota gratuit, les documents en attente sont conservés au maximum 3 jours.
- Les clés, les jetons et les documents restent sur le PC et le téléphone ; les données du téléphone sont exclues des sauvegardes du système. L’option **App lock** (Verrouillage de l’application) de l’application du téléphone demande le verrouillage d’écran du téléphone à l’ouverture et masque son contenu dans les applications récentes et sur les captures d’écran.

## Retirer et ajouter de nouveau

- **Retirer un téléphone sur le PC** : choisissez **Retirer** à côté de lui dans **Lecture sur téléphone…**. Le PC change de clé et envoie la nouvelle aux autres téléphones ; le téléphone retiré ne peut plus lire ce qui est envoyé ensuite. Sa liste indique que le PC l’a retiré ; scannez un nouveau code pour l’ajouter de nouveau.
- **Retirer un PC sur le téléphone** : **Settings → PCs → Remove** (Paramètres → PC → Retirer) : le téléphone ne reçoit plus rien de ce PC.

## Quotas

- **Gratuit** : une boîte de réception contient jusqu’à 5 Mo non encore récupérés, conservés jusqu’à 3 jours ; un document (images comprises) peut atteindre 2 Mo une fois chiffré ; jusqu’à 20 documents par jour.
- Ce sont les limites gratuites ; une édition qui en propose de plus grandes les décrit dans son propre guide.
- L’envoi et la réception nécessitent une connexion réseau ; la lecture de ce qui est déjà arrivé, non.

## Dépannage

- **Le code a déjà servi ou a expiré** : choisissez **Afficher un nouveau code QR** ou **Obtenir un nouveau code** sur le PC.
- **Le stockage refuse les requêtes pour l’instant (503)** : sans doute trop de requêtes pour la limite du service ; réessayez dans quelques minutes.
- **Le téléphone indique qu’un PC l’a retiré** : affichez de nouveau un code QR sur ce PC et scannez-le.
- **Rien n’arrive** : tirez la liste vers le bas pour vérifier à nouveau ; si rien n’arrive toujours, vérifiez que le PC a indiqué l’envoi et que ce téléphone figure toujours dans la liste de **Lecture sur téléphone…** sur le PC.
- **Le téléphone indique que certains documents nécessitent une mise à jour de l’application** : le PC a utilisé un format plus récent ; mettez à jour l’application du téléphone.
- **Le PC indique qu’il termine un changement de clé après le retrait d’un téléphone** : la nouvelle clé n’a pas encore pu être envoyée ; les envois attendent qu’elle le soit, et une nouvelle tentative a lieu dès que la connexion revient.
- **Le PC indique que son association est perdue et propose de recommencer** : la clé de la boîte de réception enregistrée sur ce PC est illisible ; après **Recommencer**, ajoutez de nouveau vos téléphones.
