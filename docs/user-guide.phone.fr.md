# Guide d’Envoyer au téléphone

Typedown peut envoyer le document Markdown que vous modifiez à votre téléphone pour le lire. Le PC se charge de la mise en page (formules, Mermaid et autres diagrammes, coloration du code) et le téléphone n’affiche que le résultat : ce que vous y lisez correspond donc à un export depuis le PC, et fonctionne hors ligne une fois reçu. L’application du téléphone sert uniquement à lire ; elle ne modifie rien.

L’application du téléphone n’existe pour l’instant qu’en anglais et en chinois ; ses boutons sont donc indiqués ici en anglais.

## Préparation

1. Installez l’application **Typeleaf Markdown** sur le téléphone (Android 8.0 ou ultérieur). Où l’obtenir (Google Play ou l’APK directement) : https://typeleaf.uk/phone
2. Sur le PC, ouvrez Typedown et choisissez **Fichier → Exporter → Lecture sur téléphone…** : une fenêtre affiche un code QR.
3. Dans l’application du téléphone, choisissez **Scan pairing code** (Scanner le code d’association) et scannez le code QR du PC. Quand le téléphone indique que le PC est ajouté et que la fenêtre du PC montre qu’un téléphone a été ajouté, tout est prêt.

Le code QR est la clé de la boîte de réception de ce PC : il se masque au bout d’une minute environ (**Nouveau code** l’affiche de nouveau) et ne fonctionne qu’une fois, pendant 10 minutes. N’en faites pas de capture d’écran et ne l’envoyez à personne.

### Si le téléphone ne parvient pas à scanner le code

- **Code d’association** : dans la fenêtre **Lecture sur téléphone…** du PC, choisissez **Impossible de scanner ? Utiliser un code d’association** ; la fenêtre affiche 8 lettres (par exemple `KQPM-TXRD`). Sur le téléphone, choisissez **Enter pairing code** (Saisir un code d’association) et tapez-les (majuscules ou minuscules, le tiret est facultatif). Un code d’association ne fonctionne qu’une fois, pendant 10 minutes ; une seule erreur de saisie le rend inutilisable, et il faut en obtenir un nouveau sur le PC. Gardez la fenêtre du PC ouverte pendant l’association.
- **Paste pairing text** (Coller le texte d’association) : le texte du code QR peut aussi parvenir au téléphone par un autre moyen et être collé avec **Paste pairing text**.

Un PC peut ajouter plusieurs téléphones et un téléphone plusieurs PC (jusqu’à 8 appareils par boîte de réception, PC compris).

## Envoi

- Le document ouvert, choisissez **Fichier → Exporter → Envoyer au téléphone**, ou l’icône du téléphone dans la barre d’état (elle devient un anneau pendant l’envoi). Une carte en haut à droite indique l’envoi en cours, puis affiche le résultat.
- Envoyer de nouveau le même document le met à jour sur le téléphone, qui conserve la version précédente (**Previous version** (Version précédente) dans le menu du document).
- **Images** : les images situées à côté du document et ailleurs sur ce PC sont envoyées avec lui (8 Mo maximum chacune, environ 9 Mo au total ; celles qui dépassent sont laissées de côté et le résultat le signale). Les images web ne sont pas incluses, et le téléphone ne les charge que si vous choisissez **Load web pictures** (Charger les images web) dans le menu du lecteur.
- **Un nouveau document non enregistré** peut aussi être envoyé ; le renvoyer tant qu’il reste ouvert met à jour le même document.

## Réception et lecture sur le téléphone

- **Réception** : le téléphone vérifie s’il y a de nouveaux documents quand vous ouvrez l’application ou y revenez, et quand vous tirez la liste vers le bas.
- **La liste** : les plus récents d’abord, les favoris en haut ; recherche dans les titres, les PC, les noms de fichiers et le texte ; balayez vers la gauche pour supprimer (avec **Undo** (Annuler)) ; le menu de chaque document propose **Favourite** (Favori), **Previous version** (Version précédente), **Share Markdown** (Partager le Markdown) et **Delete** (Supprimer).
- **Lecture** : la barre s’efface quand vous descendez dans le texte et revient quand vous remontez ou touchez le texte ; elle contient la table des matières et un menu. Les réglages de lecture définissent la taille du texte, l’interligne et le thème (système, clair, sombre, sépia). Touchez une image pour l’afficher en plein écran et pincez pour zoomer ; les liens web s’ouvrent dans le navigateur du téléphone. Un document s’ouvre là où vous l’aviez laissé.

## Confidentialité et sécurité

- Les documents sont chiffrés sur le PC avec une clé générée aléatoirement (AES-256-GCM) et transitent par le relais Typeleaf, qui ne conserve que le texte chiffré et ne peut pas le lire ; aucun compte n’est à créer.
- Le relais supprime le texte chiffré dès que tous les téléphones l’ont reçu ; ce qui n’est pas récupéré est supprimé au bout de 3 à 15 jours selon le quota.
- Les clés, les jetons et les documents restent sur le PC et le téléphone ; les données du téléphone sont exclues des sauvegardes du système. L’option **App lock** (Verrouillage de l’application) de l’application du téléphone demande le verrouillage d’écran du téléphone à l’ouverture et masque son contenu dans les applications récentes et sur les captures d’écran.

## Retirer et ajouter de nouveau

- **Retirer un téléphone sur le PC** : choisissez **Retirer** à côté de lui dans **Lecture sur téléphone…**. Le PC change de clé et envoie la nouvelle aux autres téléphones ; le téléphone retiré ne peut plus lire ce qui est envoyé ensuite. Sa liste indique que le PC l’a retiré ; scannez un nouveau code pour l’ajouter de nouveau.
- **Retirer un PC sur le téléphone** : **Settings → PCs → Remove** (Paramètres → PC → Retirer) : le téléphone ne reçoit plus rien de ce PC.

## Quotas

- **Gratuit** : une boîte de réception contient jusqu’à 5 Mo non encore récupérés, conservés jusqu’à 3 jours ; un document (images comprises) peut atteindre 2 Mo une fois chiffré ; jusqu’à 20 documents par jour. Les utilisateurs de Typedown peuvent aussi utiliser ce niveau.
- **Pro** : 25 Mo, conservés 7 jours ; un document jusqu’à 10 Mo ; jusqu’à 100 par jour.
- **Store Plus** (bientôt disponible) : 50 Mo, conservés 15 jours ; un document jusqu’à 25 Mo ; jusqu’à 200 par jour.
- **Pendant la phase de test** (jusqu’à fin 2026), tout le monde bénéficie au moins du quota Pro.
- L’envoi et la réception nécessitent une connexion réseau ; la lecture de ce qui est déjà arrivé, non.

## Dépannage

- **Le code a déjà servi ou a expiré** : affichez un nouveau code QR ou obtenez un nouveau code d’association sur le PC.
- **Le téléphone indique qu’un PC l’a retiré** : affichez de nouveau un code QR sur ce PC et scannez-le.
- **Rien n’arrive** : tirez la liste vers le bas pour vérifier à nouveau ; si rien n’arrive toujours, vérifiez que le PC a indiqué l’envoi et que ce téléphone figure toujours dans la liste de **Lecture sur téléphone…** sur le PC.
- **Le téléphone indique que certains documents nécessitent une mise à jour de l’application** : le PC a utilisé un format plus récent ; mettez à jour l’application du téléphone.
- **Le PC indique qu’il termine un changement de clé après le retrait d’un téléphone** : la nouvelle clé n’a pas encore pu être envoyée ; les envois attendent qu’elle le soit, et une nouvelle tentative a lieu dès que la connexion revient.
- **Le PC indique que son association est perdue et propose de recommencer** : la clé de la boîte de réception enregistrée sur ce PC est illisible ; après **Recommencer**, ajoutez de nouveau vos téléphones.
