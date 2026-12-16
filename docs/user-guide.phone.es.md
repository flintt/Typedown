# Guía de Enviar al teléfono

Typedown puede enviar el documento Markdown que estás editando a tu teléfono para leerlo. El PC hace la composición (fórmulas, Mermaid y otros diagramas, resaltado de código) y el teléfono solo muestra el resultado, así que lo que lees allí coincide con una exportación desde el PC, y funciona sin conexión una vez recibido. La aplicación del teléfono solo sirve para leer; no edita.

Por ahora, la aplicación del teléfono solo está en inglés y chino, así que aquí sus botones aparecen en inglés.

## Preparación

1. Instala la aplicación **Typeleaf Markdown** en el teléfono (Android 8.0 o posterior). Dónde conseguirla (Google Play o el APK directamente): https://typeleaf.uk/phone
2. En el PC, abre Typedown y elige **Archivo → Exportar → Lectura en el teléfono…**. Si aún no has añadido ningún teléfono, la ventana pasa directamente a **Agregar un teléfono** y muestra un código QR (otro pequeño debajo solo abre la página de descarga de la aplicación; no sirve para vincular). Si ya hay teléfonos añadidos, primero los muestra en una lista; **Agregar un teléfono** muestra el código QR.
3. En la aplicación del teléfono elige **Scan pairing code** (Escanear código de vinculación) y escanea el código QR del PC. Cuando el teléfono indique que se ha añadido y la ventana del PC muestre que se añadió un teléfono, ya está todo listo.

El código QR es la llave del buzón de este PC: se oculta al cabo de un minuto más o menos (**Mostrar un código QR nuevo** muestra otro) y funciona una sola vez, durante 10 minutos. No le hagas captura ni se lo envíes a nadie. El código QR y el código de vinculación se muestran de uno en uno, y el enlace de debajo cambia de uno a otro; **Cancelar** vuelve a la lista de teléfonos.

### Si el teléfono no puede escanear el código

- **Código de vinculación**: en la ventana **Lectura en el teléfono…** del PC elige **¿No puedes escanear? Usa un código de vinculación**; en lugar del código QR aparecen 8 letras, por ejemplo `KQPM-TXRD` (**Usar el código QR** vuelve atrás). En el teléfono elige **Enter pairing code** (Introducir código de vinculación) y escríbelas (da igual mayúsculas o minúsculas; el guion es opcional). Un código de vinculación funciona una sola vez, durante 10 minutos; un solo intento fallido lo invalida, y tendrás que pedir uno nuevo en el PC. Mantén abierta la ventana del PC mientras se vincula.
- **Paste pairing text** (Pegar texto de vinculación): el texto del código QR también puede llegar al teléfono por otra vía y pegarse con **Paste pairing text**.

Un PC puede añadir varios teléfonos y un teléfono puede añadir varios PC (hasta 8 dispositivos por buzón, contando el PC). El lápiz junto a un teléfono de la lista le pone un nombre (solo se guarda en este PC).

### Enviar a través de tu propio almacenamiento en la nube

En lugar del servidor de retransmisión predeterminado puedes usar tu propio almacenamiento WebDAV (Nextcloud, un NAS, Jianguoyun…) o compatible con S3 (Cloudflare R2, MinIO, Aliyun OSS, Tencent COS…):

1. En **Configuración → Almacenamiento en la nube** elige **Agregar almacenamiento en la nube…**, escribe un nombre, la dirección, el usuario y la contraseña (en S3: el punto de conexión, la región y la clave de acceso), elige **Probar conexión** y luego **Guardar**. Las contraseñas y claves se guardan en este PC, cifradas para tu cuenta de Windows; quitar una conexión en esa página no borra nada del almacenamiento.
2. En **Lectura en el teléfono…** elige **Cambiar…** arriba, selecciona ese almacenamiento en **Adónde van los documentos**, indica la carpeta del buzón de los teléfonos (en S3, también el bucket) —se recomienda que los teléfonos usen otras credenciales— y elige **Guardar y usar**. Si aún no has añadido ningún almacenamiento, **Agregar almacenamiento en la nube…** abre la página de configuración, y **Volver a Lectura en el teléfono** te deja continuar una vez añadido.
3. Al añadir un teléfono, primero se pide una frase de contraseña para el código QR (6 caracteres o más) y luego eliges **Mostrar código QR**; tras escanear, escribe la misma frase en el teléfono. El código es denso: si el teléfono no logra leerlo, **Ver más grande** (o un clic en el código) lo amplía a toda la ventana; un clic en cualquier sitio o Esc lo cierra.

Algunos servicios limitan las solicitudes (las cuentas gratuitas de Jianguoyun, unas 600 cada 30 minutos) y, si se superan, responden 503 durante un tiempo. El PC busca un teléfono nuevo cada 5 segundos, solo mientras se muestra un código QR o un código de vinculación; si recibe un 503, se detiene, explica el motivo en la parte superior de la ventana y, al cabo de unos minutos, vuelve a funcionar.

## Envío

- Con el documento abierto, elige **Archivo → Exportar → Enviar al teléfono**, o el icono del teléfono en la barra de estado (se convierte en un círculo mientras envía). Una tarjeta arriba a la derecha indica que se está enviando y luego muestra el resultado.
- Si vuelves a enviar el mismo documento, se actualiza en el teléfono, que conserva la versión anterior (**Previous version** (Versión anterior) en el menú del documento).
- **Imágenes**: las imágenes junto al documento y en otros lugares de este PC se envían con él (8 MB cada una como máximo, unos 9 MB en total; las que superen ese límite se quedan fuera y el resultado lo indica). Las imágenes web no se empaquetan, y el teléfono no las carga hasta que eliges **Load web pictures** (Cargar imágenes web) en el menú del lector.
- **Un documento nuevo sin guardar** también se puede enviar; si lo vuelves a enviar mientras sigue abierto, se actualiza el mismo.

### Varios a la vez

- **Arrastrar al área de edición**: arrastra uno o varios archivos Markdown o de texto (o una carpeta: los archivos que están directamente en ella) desde el Explorador de archivos o la barra lateral al área de edición. En ella aparecen dos zonas, **Abrir** y una franja **Enviar al teléfono** a lo largo de su parte inferior; la que está bajo el puntero se ilumina. Si los sueltas en **Enviar al teléfono**, los archivos van primero a una tarjeta, nunca directamente al teléfono; si los sueltas en **Abrir**, se abren como siempre.
- **Varios en la barra lateral**: Ctrl+clic selecciona archivos uno a uno, y Shift+clic, un intervalo seguido; haz clic derecho en uno de ellos y elige **Enviar n documentos al teléfono…**.
- **La tarjeta**: cada documento con su nombre y tamaño. Primero se comprueba cada uno (se compone y se empaquetan sus imágenes), y Enviar está disponible cuando lo están todos; el que no puede enviarse aparece atenuado con el motivo (demasiado grande, no se puede leer, supera el límite de tamaño por documento o el número de hoy). Con el servidor de retransmisión indica también cuántos de ellos se pueden enviar. Un documento con cambios sin guardar se envía tal como está en el editor. Con dos teléfonos o más, marca a cuáles enviarlos. Elige **Enviar n**.
- **Durante el envío**: los documentos se componen y se envían en segundo plano, uno a uno, sin cambiar de pestaña, y tú sigues editando. La barra de estado muestra «Enviando 2/5» junto al icono del teléfono, con un botón para detenerlo. Al terminar, un aviso enumera cada resultado; **Reintentar los no enviados (n)** envía el resto. Si cierras la última ventana durante el envío, primero se te pregunta: seguir enviando, o detener y cerrar.
- Hasta 20 a la vez: si sueltas más de 20 no se envía ninguno, así que suéltalos en grupos más pequeños. Los archivos que no son Markdown ni texto se omiten.

## Recepción y lectura en el teléfono

- **Recepción**: el teléfono busca documentos nuevos al abrir la aplicación o volver a ella, y al deslizar la lista hacia abajo.
- **La lista**: lo más reciente primero, los favoritos arriba; busca en títulos, PC, nombres de archivo y texto; desliza a la izquierda para eliminar (con **Undo** (Deshacer)); el menú de cada documento tiene **Favourite** (Favorito), **Previous version** (Versión anterior), **Share Markdown** (Compartir Markdown) y **Delete** (Eliminar).
- **Lectura**: la barra se oculta al leer hacia abajo y vuelve al desplazarte hacia arriba o tocar el texto; contiene el índice y un menú. Los ajustes de lectura fijan el tamaño del texto, el interlineado y el tema (sistema, claro, oscuro, sepia). Toca una imagen para verla a pantalla completa y pellizca para ampliarla; los enlaces web se abren en el navegador del teléfono. Un documento se abre donde lo dejaste.

## Privacidad y seguridad

- Los documentos se cifran en el PC con una clave generada al azar (AES-256-GCM) y pasan por el servidor de retransmisión de Typeleaf, que solo guarda el texto cifrado y no puede leerlo; no hace falta crear ninguna cuenta.
- El servidor de retransmisión elimina el contenido cifrado cuando todos los teléfonos vinculados confirman la recepción. Con la cuota gratuita, los documentos pendientes se conservan hasta 3 días.
- Las claves, los tokens y los documentos se quedan en el PC y en el teléfono; los datos del teléfono quedan fuera de las copias de seguridad del sistema. La opción **App lock** (Bloqueo de la aplicación) de la aplicación del teléfono pide el bloqueo de pantalla del teléfono al abrirse y oculta su contenido en las aplicaciones recientes y en las capturas de pantalla.

## Quitar y volver a añadir

- **Quitar un teléfono en el PC**: elige **Quitar** junto a él en **Lectura en el teléfono…**. El PC cambia la clave y envía la nueva a los demás teléfonos; el teléfono quitado no puede leer nada de lo que se envíe después. Su lista indica que el PC lo ha quitado; escanea un código nuevo para volver a añadirlo.
- **Quitar un PC en el teléfono**: **Settings → PCs → Remove** (Ajustes → PC → Quitar): el teléfono deja de recibir de ese PC.

## Límites

- **Gratis**: un buzón admite hasta 5 MB aún no recogidos, guardados hasta 3 días; un documento (con sus imágenes) puede ocupar hasta 2 MB cifrado; hasta 20 documentos al día.
- Estos son los límites gratuitos; una edición que ofrezca límites mayores los describe en su propia guía.
- Enviar y recibir requieren red; leer lo que ya ha llegado, no.

## Solución de problemas

- **El código ya se usó o ha caducado**: elige **Mostrar un código QR nuevo** u **Obtener un código nuevo** en el PC.
- **El almacenamiento rechaza las solicitudes por ahora (503)**: lo más probable es que se hayan hecho más solicitudes de las que permite el servicio; vuelve a intentarlo dentro de unos minutos.
- **El teléfono dice que un PC lo ha quitado**: vuelve a mostrar un código QR en ese PC y escanéalo.
- **No llega nada**: desliza la lista hacia abajo para volver a comprobar; si sigue sin llegar nada, comprueba que el PC indicó que se envió y que este teléfono sigue en la lista de **Lectura en el teléfono…** del PC.
- **El teléfono dice que algunos documentos necesitan actualizar la aplicación**: el PC usó un formato más reciente; actualiza la aplicación del teléfono.
- **El PC dice que está terminando un cambio de clave tras quitar un teléfono**: la clave nueva aún no se ha podido enviar; los envíos esperan hasta que se envíe, y se reintenta en cuanto haya conexión.
- **El PC dice que se ha perdido su vinculación y ofrece empezar de nuevo**: la clave del buzón guardada en este PC no se puede leer; después de **Empezar de nuevo**, vuelve a añadir tus teléfonos.
