# Guía de Enviar al teléfono

Typedown puede enviar el documento Markdown que estás editando a tu teléfono para leerlo. El PC hace la composición (fórmulas, Mermaid y otros diagramas, resaltado de código) y el teléfono solo muestra el resultado, así que lo que lees allí coincide con una exportación desde el PC, y funciona sin conexión una vez recibido. La aplicación del teléfono solo sirve para leer; no edita.

Por ahora, la aplicación del teléfono solo está en inglés y chino, así que aquí sus botones aparecen en inglés.

## Preparación

1. Instala la aplicación **Typeleaf Markdown** en el teléfono (Android 8.0 o posterior). Dónde conseguirla (Google Play o el APK directamente): https://typeleaf.uk/phone
2. En el PC, abre Typedown y elige **Archivo → Exportar → Lectura en el teléfono…**: se abre una ventana con un código QR.
3. En la aplicación del teléfono elige **Scan pairing code** (Escanear código de vinculación) y escanea el código QR del PC. Cuando el teléfono indique que se ha añadido y la ventana del PC muestre que se añadió un teléfono, ya está todo listo.

El código QR es la llave del buzón de este PC: se oculta al cabo de un minuto más o menos (**Código nuevo** lo vuelve a mostrar) y funciona una sola vez, durante 10 minutos. No le hagas captura ni se lo envíes a nadie.

### Si el teléfono no puede escanear el código

- **Código de vinculación**: en la ventana **Lectura en el teléfono…** del PC elige **¿No puedes escanear? Usa un código de vinculación**; la ventana muestra 8 letras (por ejemplo, `KQPM-TXRD`). En el teléfono elige **Enter pairing code** (Introducir código de vinculación) y escríbelas (da igual mayúsculas o minúsculas; el guion es opcional). Un código de vinculación funciona una sola vez, durante 10 minutos; un solo intento fallido lo invalida, y tendrás que pedir uno nuevo en el PC. Mantén abierta la ventana del PC mientras se vincula.
- **Paste pairing text** (Pegar texto de vinculación): el texto del código QR también puede llegar al teléfono por otra vía y pegarse con **Paste pairing text**.

Un PC puede añadir varios teléfonos y un teléfono puede añadir varios PC (hasta 8 dispositivos por buzón, contando el PC).

## Envío

- Con el documento abierto, elige **Archivo → Exportar → Enviar al teléfono**, o el icono del teléfono en la barra de estado (se convierte en un círculo mientras envía). Una tarjeta arriba a la derecha indica que se está enviando y luego muestra el resultado.
- Si vuelves a enviar el mismo documento, se actualiza en el teléfono, que conserva la versión anterior (**Previous version** (Versión anterior) en el menú del documento).
- **Imágenes**: las imágenes junto al documento y en otros lugares de este PC se envían con él (8 MB cada una como máximo, unos 9 MB en total; las que superen ese límite se quedan fuera y el resultado lo indica). Las imágenes web no se empaquetan, y el teléfono no las carga hasta que eliges **Load web pictures** (Cargar imágenes web) en el menú del lector.
- **Un documento nuevo sin guardar** también se puede enviar; si lo vuelves a enviar mientras sigue abierto, se actualiza el mismo.

## Recepción y lectura en el teléfono

- **Recepción**: el teléfono busca documentos nuevos al abrir la aplicación o volver a ella, y al deslizar la lista hacia abajo.
- **La lista**: lo más reciente primero, los favoritos arriba; busca en títulos, PC, nombres de archivo y texto; desliza a la izquierda para eliminar (con **Undo** (Deshacer)); el menú de cada documento tiene **Favourite** (Favorito), **Previous version** (Versión anterior), **Share Markdown** (Compartir Markdown) y **Delete** (Eliminar).
- **Lectura**: la barra se oculta al leer hacia abajo y vuelve al desplazarte hacia arriba o tocar el texto; contiene el índice y un menú. Los ajustes de lectura fijan el tamaño del texto, el interlineado y el tema (sistema, claro, oscuro, sepia). Toca una imagen para verla a pantalla completa y pellizca para ampliarla; los enlaces web se abren en el navegador del teléfono. Un documento se abre donde lo dejaste.

## Privacidad y seguridad

- Los documentos se cifran en el PC con una clave generada al azar (AES-256-GCM) y pasan por el servidor de retransmisión de Typeleaf, que solo guarda el texto cifrado y no puede leerlo; no hace falta crear ninguna cuenta.
- El servidor de retransmisión elimina el texto cifrado en cuanto todos los teléfonos lo tienen; lo que no se recoja se elimina al cabo de 3 a 15 días, según los límites.
- Las claves, los tokens y los documentos se quedan en el PC y en el teléfono; los datos del teléfono quedan fuera de las copias de seguridad del sistema. La opción **App lock** (Bloqueo de la aplicación) de la aplicación del teléfono pide el bloqueo de pantalla del teléfono al abrirse y oculta su contenido en las aplicaciones recientes y en las capturas de pantalla.

## Quitar y volver a añadir

- **Quitar un teléfono en el PC**: elige **Quitar** junto a él en **Lectura en el teléfono…**. El PC cambia la clave y envía la nueva a los demás teléfonos; el teléfono quitado no puede leer nada de lo que se envíe después. Su lista indica que el PC lo ha quitado; escanea un código nuevo para volver a añadirlo.
- **Quitar un PC en el teléfono**: **Settings → PCs → Remove** (Ajustes → PC → Quitar): el teléfono deja de recibir de ese PC.

## Límites

- **Gratis**: un buzón admite hasta 5 MB aún no recogidos, guardados hasta 3 días; un documento (con sus imágenes) puede ocupar hasta 2 MB cifrado; hasta 20 documentos al día. Los usuarios de Typedown también pueden usar este nivel.
- **Pro**: 25 MB, guardados 7 días; un documento de hasta 10 MB; hasta 100 al día.
- **Store Plus** (próximamente): 50 MB, guardados 15 días; un documento de hasta 25 MB; hasta 200 al día.
- **Durante la fase de prueba** (hasta finales de 2026) todos tienen al menos los límites de Pro.
- Enviar y recibir requieren red; leer lo que ya ha llegado, no.

## Solución de problemas

- **El código ya se usó o ha caducado**: muestra un código QR nuevo u obtén un código de vinculación nuevo en el PC.
- **El teléfono dice que un PC lo ha quitado**: vuelve a mostrar un código QR en ese PC y escanéalo.
- **No llega nada**: desliza la lista hacia abajo para volver a comprobar; si sigue sin llegar nada, comprueba que el PC indicó que se envió y que este teléfono sigue en la lista de **Lectura en el teléfono…** del PC.
- **El teléfono dice que algunos documentos necesitan actualizar la aplicación**: el PC usó un formato más reciente; actualiza la aplicación del teléfono.
- **El PC dice que está terminando un cambio de clave tras quitar un teléfono**: la clave nueva aún no se ha podido enviar; los envíos esperan hasta que se envíe, y se reintenta en cuanto haya conexión.
- **El PC dice que se ha perdido su vinculación y ofrece empezar de nuevo**: la clave del buzón guardada en este PC no se puede leer; después de **Empezar de nuevo**, vuelve a añadir tus teléfonos.
