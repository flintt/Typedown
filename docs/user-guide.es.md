# Guía del usuario de Typedown

Typedown es un editor de Markdown WYSIWYG para Windows: lo que ves mientras escribes es la página ya con formato, y lo que se guarda es un archivo de texto `.md` normal que cualquier editor puede abrir.

Esta guía corresponde a la versión 1.4. Los nombres de menús y opciones aparecen tal como se muestran en la interfaz en español; puedes cambiar el idioma de la interfaz en **Configuración → General**.

- [1. Inicio rápido](#1-inicio-rápido)
- [2. Cuatro modos](#2-cuatro-modos)
- [3. Formato y atajos](#3-formato-y-atajos)
- [4. Imágenes](#4-imágenes)
- [5. Subida de imágenes](#5-subida-de-imágenes)
- [6. Temas](#6-temas)
- [7. Exportar, imprimir y compartir](#7-exportar-imprimir-y-compartir)
- [8. Carpetas remotas (WebDAV / S3)](#8-carpetas-remotas-webdav--s3)
- [9. Preguntas frecuentes](#9-preguntas-frecuentes)

---

## 1. Inicio rápido

**Abrir un archivo**: Archivo → Abrir (Ctrl+O), o arrastra un archivo `.md` a la ventana. Cada documento tiene su propia pestaña; cambia de pestaña con Ctrl+Tab / Ctrl+Shift+Tab y cierra una con Ctrl+W. La rueda del ratón sobre la barra de pestañas también cambia de pestaña: después de la última vuelve a la primera; si desactivas **Configuración → General → La rueda del ratón da la vuelta a las pestañas**, se detiene en cada extremo.

**Abrir una carpeta**: Archivo → Abrir carpeta. La barra lateral de la izquierda (Ctrl+Shift+L la muestra u oculta; **Configuración → Apariencia → Barra lateral a la derecha** la pasa a la derecha) tiene dos páginas:

- **Archivos**: los documentos de la carpeta. Un clic muestra una vista previa del archivo (la pestaña se sustituye cuando abres otro archivo); un doble clic lo abre de verdad. La lupa de la parte superior de la barra lateral busca en toda la carpeta (Ctrl+Shift+F): primero se listan los nombres de archivos y carpetas, en Nombres de archivo, y luego, a medida que se encuentran, los archivos cuyo texto contiene las palabras, en Contenido. Un archivo cuyo nombre y texto coinciden a la vez aparece una sola vez, en Nombres de archivo, marcado con «También coincide el contenido». Nombres de archivo muestra cinco hasta que eliges Mostrar todos; el encabezado de un grupo lo pliega. Al hacer clic en una carpeta, se muestra en el árbol de Archivos; al hacer clic en un archivo, se abre y, si su texto coincidía, se buscan en él las palabras. La búsqueda mira primero en la carpeta del documento que tienes delante y luego en la carpeta que muestra el árbol de Archivos; cuando el documento no está en esa carpeta, los archivos que lo acompañan aparecen con el nombre de su carpeta delante Los dos botones a la derecha del nombre de la carpeta, arriba en el panel lateral, crean un **Nuevo archivo** o una **Nueva carpeta** en esa carpeta; el espacio libre bajo la última fila del árbol ofrece lo mismo con el botón derecho.
- **Esquema**: los encabezados del documento actual; haz clic en uno para ir a él. Mientras escribes (también en el modo de código fuente), se resalta el encabezado bajo el que te encuentras

**Guardar**: Ctrl+S; Guardar como es Ctrl+Shift+S. La primera vez que se guarda un documento nuevo, el nombre de archivo propuesto es su primer título de nivel 1 (`# Título`). Los cambios sin guardar se copian con regularidad y, si la aplicación se cierra de forma inesperada, se restauran la próxima vez que la abras. Al volver a iniciarla, las pestañas que tenías abiertas la última vez reaparecen automáticamente. Al cerrar un documento con cambios sin guardar, se te pregunta si quieres guardarlos; con **Configuración → General → Conservar los cambios sin guardar al cerrar** activado no pregunta, y los documentos sin guardar vuelven tal como estaban, todavía marcados como sin guardar.

**Un archivo modificado por otro programa**: se vuelve a cargar (**Recargar automáticamente ante cambios externos**), preguntando antes (**Preguntar antes de recargar**). Si lo desactivas, un documento en el que no tienes cambios sin guardar se carga del disco al momento, sin ninguna ventana; si tienes cambios sin guardar, sigue preguntando antes, para que no pierdas nada de tu texto. Para cargar la versión del disco incluso entonces, sin preguntar, activa **Recargar un archivo cambiado en el disco aunque haya cambios sin guardar** (desactivado de forma predeterminada): tus cambios se guardan como una copia que Ctrl+Z recupera. Cuando sí aparece la pregunta y tienes cambios propios, no se pierde ninguna de las dos versiones: **Conservar la mía** es la opción predeterminada (Enter), y la versión del disco se guarda como copia; con **Recargar**, la tuya se guarda como copia y Ctrl+Z la recupera. Las copias están en la carpeta Backup\Kept de los datos de la aplicación; la pregunta muestra la ruta completa. Un guardado que encuentra el archivo cambiado por otro programa sin que se haya notado (por ejemplo, con **Recargar automáticamente ante cambios externos** desactivado en ese momento) también pregunta antes en lugar de sobrescribirlo, y el guardado automático no escribe nada mientras se te pregunta. Un documento que vuelves a abrir regresa al punto donde estabas editando (**Recordar la posición del cursor**). Las tres opciones están en **Configuración → General**.

**Codificaciones de archivo**: un archivo sin BOM se lee en la codificación que indica su contenido: UTF-8, GBK / GB18030, Big5, Shift-JIS, EUC-KR, Windows-1251 / 1252 o UTF-16 sin marca. Un archivo que no se puede volver a leer exactamente igual nunca se sobrescribe con el guardado automático, y un guardado manual pregunta antes si quieres guardarlo como UTF-8; el elemento de codificación de la barra de estado lo vuelve a abrir con otra codificación.

**Configuración**: Ctrl+, o el engranaje de la esquina superior derecha de la ventana.

**Aplicación predeterminada**: el instalador te deja elegir si los archivos `.md` se abren con esta aplicación de forma predeterminada; en cualquier caso aparece en «Abrir con» y en Aplicaciones predeterminadas de Windows. Al desinstalarla, desaparece de ahí.

El menú **Ayuda**: **Guía del usuario** (esta guía), **Métodos abreviados** (la página de métodos abreviados de la configuración), los comentarios (consulta la sección 9) y **Acerca de**.

**Página de inicio**: una pestaña en blanco muestra la página de inicio: un documento nuevo, abrir un archivo o una carpeta, tus favoritos y los archivos y carpetas que abriste recientemente. Basta con empezar a escribir para hacerlo en el documento en blanco. Archivo → Inicio (Ctrl+Shift+H) o el ⌂ de la izquierda de la barra de pestañas la vuelve a mostrar sin cerrar nada. Se puede desactivar en Configuración → General → Al iniciar.

**Archivos recientes y favoritos**: Archivo → Abrir reciente lista archivos y, en su submenú Carpetas, carpetas. Cada entrada muestra el nombre y la carpeta en la que está; pasa el puntero por encima para ver la ruta completa. Un archivo o una carpeta que ya no existe aparece atenuado. Haz clic derecho en una entrada (o pulsa Delete) para quitarla; **Borrar archivos recientes**, y **Borrar carpetas recientes** en el submenú Carpetas, vacían las dos listas por separado. En **Configuración → General** puedes desactivar **Recordar archivos abiertos recientemente** o vaciar ambas listas a la vez con **Borrar archivos y carpetas recientes**. Haz clic derecho en un archivo o una carpeta de la barra lateral, o en una pestaña, para añadirlo a tus favoritos, que aparecen encima del árbol de archivos; para la carpeta que muestra el árbol, haz clic derecho en el espacio libre del árbol o en el nombre de la carpeta en la parte superior de la barra lateral → **Agregar a favoritos**. Un archivo o una carpeta que eliminas del árbol (clic derecho → **Eliminar**) va a la Papelera de reciclaje y desaparece del árbol, aunque sea un documento abierto. El nombre de la carpeta en la parte superior de la barra lateral abre un menú para subir un nivel, ir a una carpeta superior o a una carpeta favorita o reciente.

**Otras opciones que conviene conocer**:

- **Configuración → Apariencia → Modo compacto**: la barra de menús y el título en la misma fila
- **Configuración → Apariencia → Animaciones de ventana** (desactivado de forma predeterminada): desactivado, las páginas, la barra lateral y los menús aparecen al instante, y la configuración se abre y se cierra más rápido; activado, las páginas entran deslizándose y los menús aparecen con un fundido
- **Configuración → General → Permitir automatización local** (desactivado de forma predeterminada): los programas que ejecutas en este equipo pueden leer y editar los documentos abiertos; el título de la ventana indica cuándo hay uno conectado. **Resaltar los cambios hechos por programas** resalta brevemente el texto que ha cambiado uno de esos programas
- **Configuración → General → Liberar memoria al minimizar** (desactivado de forma predeterminada): el editor de una ventana minimizada devuelve la memoria que puede (alrededor de 1 GB con un documento largo); la ventana puede tardar un poco más en volver
- **Configuración → General → Editor de Markdown predeterminado**: **Abrir aplicaciones predeterminadas** abre Aplicaciones predeterminadas en la Configuración de Windows, donde elige esta aplicación para los archivos `.md` (Windows no deja que una aplicación se haga predeterminada a sí misma: la elige usted allí una vez)

---

## 2. Cuatro modos

| Modo | Cómo activarlo | Para qué sirve |
|---|---|---|
| Edición visual | Predeterminado | WYSIWYG: escribes directamente sobre la página con formato |
| Modo de código fuente | Ver → Modo de código fuente, Ctrl+/ | Editar el Markdown sin procesar |
| Modo de lectura | Ver → Modo de lectura, Ctrl+Shift+R | Solo lectura, para que nada cambie por accidente; aun así puedes seleccionar y copiar |
| Modo de enfoque / Modo de máquina de escribir | F8 / F9 | El modo de enfoque atenúa los demás párrafos; el modo de máquina de escribir mantiene la línea actual en el centro de la pantalla |

En los archivos de texto sin formato (`.txt`, `.text`, `.log`, y los de configuración y datos: `.ini`, `.cfg`, `.conf`, `.json`, `.toml`, `.yaml`, `.yml`, `.xml`, `.csv`, `.tsv`) no se interpreta el Markdown: en la edición visual se presentan como prosa (sin números de línea) y en el modo de código fuente como código (con números de línea), sin resaltar `#` ni `*` en ninguno de los dos, y se cambia entre ambos como de costumbre; se guardan exactamente como estaban, salvo lo que cambies. Una parte delimitada con ` ```md ` o ` ```markdown ` se dibuja como Markdown en la edición visual, y sus líneas vuelven a mostrarse cuando el cursor entra en ella; para poner un bloque de código dentro, delimita la parte con una valla más larga (` ````md `) o con virgulillas (`~~~md`).

**El aviso en tu primera edición visual**: algunas formas de escribir se reescriben al editarse en el editor visual (HTML sin procesar, algunas formas de listas o tablas). La primera vez que editas un documento así en modo visual, una tarjeta en la parte inferior derecha indica qué puede reescribirse; para conservarlo tal cual, edítalo en el modo de código fuente. **No volver a mostrar para este documento** en la tarjeta lo desactiva para ese documento; desactivar **Avisar cuando la primera edición en modo visual pueda reescribir contenido** en la configuración lo desactiva para todos.

**Editar varios sitios a la vez (modo código fuente)**: Ctrl+clic añade un cursor donde haces clic; Alt+arrastrar hacia arriba o abajo pone un cursor en cada línea recorrida; Ctrl+D selecciona la palabra del cursor y cada pulsación siguiente añade su siguiente aparición. Lo que escribas o borres después ocurre en todos ellos; un solo Ctrl+Z lo deshace todo y Esc vuelve a un solo cursor. Ctrl+D también funciona en la edición visual: selecciona la palabra del cursor, cada pulsación siguiente añade su siguiente aparición (también en negrita, listas y tablas) y Ctrl+Shift+D suelta la última añadida y toma la siguiente; lo que escribas entonces reemplaza cada una de ellas conservando su formato (una palabra en negrita sigue en negrita), un solo Ctrl+Z lo deshace, y Esc, un clic o mover el cursor lo termina. En la edición visual todos los sitios reciben el mismo texto: no son cursores que puedas editar por separado. Con «Solo en la selección» activado en la barra de búsqueda, Ctrl+D solo busca dentro de ese rango. En el modo código fuente, Ctrl+Shift+D también salta. Alt+↑/↓ mueve la línea del cursor (o las líneas seleccionadas) una posición arriba o abajo, y Mayús+Alt+↑/↓ las copia encima o debajo. En la edición visual, Alt+↑/↓ mueve el bloque del cursor (un párrafo, un encabezado, una tabla, un bloque de código, etc.; en una lista, el elemento con sus subelementos, dentro de su lista) más allá del bloque de arriba o de abajo, y Mayús+Alt+↑/↓ lo copia encima o debajo.

F11 activa y desactiva la pantalla completa.

En **Configuración → Editor**, algunas opciones cambian lo que ves:

- **Fuente**: **Elegir…**, a su lado, lista todas las fuentes instaladas en el equipo, cada una mostrada con su propio aspecto, con un cuadro encima para buscarlas; la fuente que eliges va primero, y las fuentes de respaldo escritas detrás (una fuente china, por ejemplo) se mantienen
- **Mostrar siempre las marcas de Markdown**: las marcas de Markdown (`**`, `#`, la dirección de un enlace) se muestran en todos los párrafos, no solo donde está el cursor
- **Mostrar las líneas en blanco adicionales**: las líneas vacías entre párrafos ocupan espacio en el modo lectura y también en las exportaciones a HTML y PDF, igual que al editar; el archivo en sí no cambia
- **Unir las líneas de un párrafo**: cómo se muestra un salto de línea simple dentro de un párrafo (hecho con Shift+Enter, por ejemplo) en el modo lectura y en todas las exportaciones (HTML, PDF, imagen, Copiar como HTML). Desactivado (lo predeterminado), sigue siendo un salto de línea, como lo ves al editar; activado, se muestra como un espacio, tal como especifica Markdown, sin espacio entre caracteres chinos o japoneses. En ambos casos, para mantener un salto, termina la línea con dos espacios o una barra invertida. Al editar, las líneas siempre se muestran como están en el archivo, y el archivo no cambia
- **\( \) y \[ \] como delimitadores de fórmulas**: además de `$…$` y `$$…$$`, el `\(…\)` de LaTeX (en línea) y `\[…\]` (un bloque: `\[` y `\]` en líneas propias, o una línea entera `\[ … \]`) también se muestran como fórmulas y se exportan como fórmulas; al guardar se conservan los delimitadores tal como se escribieron. Desactivado de forma predeterminada: entonces `\(` y `\[` son corchetes escapados, como en Markdown. Una fórmula sin ningún delimitador (copiada de un OCR, por ejemplo) no se puede distinguir del texto: añade `$$` o `\[ \]` a su alrededor
- **Superíndice y subíndice** (desactivado por defecto): activado, `^texto^` se muestra como superíndice y `~texto~` como subíndice (sin espacios dentro: `x^2^`, `H~2~O`), también al exportar y copiar; `~~texto~~` sigue tachado y el archivo no cambia. Desactivado por defecto porque un `~` o `^` suelto es frecuente en texto normal (`1~6`)
- **Nuevo desde el portapapeles** (menú Archivo, Alt+Shift+N): una pestaña nueva con el texto del portapapeles pegado, mostrado - pegado como lo pega Ctrl+V (el formato de una página web, como Markdown); si no hay texto en el portapapeles, lo indica y no crea ninguna pestaña. Configuración > General > «Nuevo desde el portapapeles» también en otros programas (desactivado de forma predeterminada): la tecla funciona entonces en cualquier programa, y la ventana pasa al frente; la tecla se cambia en Métodos abreviados, y se avisa si otro programa ya la ocupa. La aplicación tiene que estar en ejecución (sin ninguna ventana abierta, activa Seguir en ejecución)
- **Buscar actualizaciones** (Configuración > Acerca de): si hay una versión más reciente, con su página de descarga; no se descarga ni se instala nada. «Buscar actualizaciones automáticamente (una vez al día)» está desactivado de forma predeterminada; si lo activas, al iniciar se comprueba una vez al día y una versión más reciente se anuncia en la parte inferior derecha de la ventana. Solo en las compilaciones con canal de publicación; una instalada desde Microsoft Store se actualiza a través de la Store y no muestra nada de esto
- **Números de línea en los bloques de código**: números junto a las líneas de un bloque de código. Con ellos activados, una línea larga de un bloque de código ya no se ajusta; se desplaza hacia los lados. Los números no se escriben en el archivo, ni se copian ni se imprimen
- **Desplazar más allá del final**: la página sigue desplazándose hasta que la última línea queda en el centro de la ventana, para que no se quede pegada abajo mientras escribes (el modo de máquina de escribir ya lo hace)
- **Seleccionar todo por pasos**: Ctrl+A selecciona primero el párrafo en el que está el cursor, después la lista, la cita u otro bloque que lo rodea, nivel a nivel, y por último todo el documento (en el modo de código fuente: el párrafo y después el documento). Activado de forma predeterminada; si lo desactivas, Ctrl+A selecciona todo de una vez
- **Teclas de Vim**: Vim en el modo de código fuente (`:w` guarda, `:q` cierra la pestaña); j/k, gg/G, ]] y / para moverte en el modo lectura. No en la edición visual

En el modo lectura, el menú contextual solo tiene opciones para copiar y Seleccionar todo:

- **Copiar**: conserva el formato al pegar en Word o en un correo
- **Copiar como texto sin formato**: quita el marcado Markdown y copia el texto tal como se ve en la página

Al editar, el menú contextual también tiene **Copiar como Markdown** (Ctrl+Shift+C), que copia el Markdown sin procesar. Desde el teclado, la tecla de menú o Shift+F10 abre el menú contextual en la posición del cursor.

**Copiar diagramas, fórmulas y tablas**: pasa el puntero sobre un diagrama, un bloque matemático o una tabla y aparece un botón de copiar en su esquina superior derecha. Un diagrama se copia como imagen: una imagen en Word, y de nuevo su Markdown al pegarlo aquí. Una fórmula pegada en Word es una ecuación que puedes seguir editando; una tabla pegada en Word o en otro editor de texto enriquecido es una tabla. Haz clic derecho en una tabla para tener también **Copiar tabla** (no en el modo de código fuente).

**Copiar una tabla como texto**: haz clic derecho en una tabla y elige **Copiar tabla como** > **Texto sin formato**, **CSV** o **TSV**, en el editor visual, el modo de lectura y el modo de código fuente. El texto sin formato alinea las columnas con espacios y pone una línea bajo el encabezado, para correos, chats y comentarios de código; CSV y TSV son para hojas de cálculo y programas (una hoja de cálculo pega TSV como celdas). Los enlaces, el código y la negrita de las celdas dan su texto, `\|` se convierte en `|`, y un `<br>` es un salto de línea en texto sin formato y CSV y un espacio en TSV. Selecciona antes algunas celdas (arrastrando sobre ellas o seleccionando de una celda a otra) y el menú pasa a ser **Copiar celdas seleccionadas como**, que copia solo esas.

**La barra de estado** (en la parte inferior de la ventana; Ver → Barra de estado la activa y desactiva):

- **Botón de modo**: su icono muestra el modo actual (visual, código fuente, lectura); un clic lista los modos. El ojo que hay a su lado pasa al modo lectura con un clic, y la etiqueta «Modo de lectura» te devuelve al modo del que venías (el modo de código fuente, si estabas en él)
- **Título actual**: el encabezado bajo el que está el cursor; un clic abre el esquema
- **Codificación y finales de línea**: por ejemplo «UTF-8 · LF». Un clic te permite cambiar los finales de línea (LF / CRLF), convertir el archivo a UTF-8 o volver a abrir un archivo sin BOM con otra codificación, como GB18030 o Big5 (no mientras haya cambios sin guardar). Oculto de forma predeterminada: haz clic derecho en la barra de estado para mostrarlo
- **Estado de guardado**: Guardado / Sin guardar / Guardado automático en pausa. Pasa el puntero por encima para ver por qué se pausó el guardado automático (por ejemplo, un archivo que no se pudo leer sin pérdidas); un clic guarda
- **Recuento de palabras**: se cuenta sobre el texto que ves en la página (sin marcado Markdown ni direcciones de enlaces; cada carácter han o kana cuenta como una palabra); con una selección, muestra la parte seleccionada. Un clic muestra los detalles: caracteres con y sin espacios, caracteres CJK, párrafos, encabezados, imágenes, enlaces y un tiempo de lectura estimado, y te deja elegir si la barra de estado muestra caracteres o palabras
- **Avisos** (la campana): los avisos que aparecieron en la parte inferior derecha durante esta sesión - una exportación escrita, una copia que no se hizo, la reescritura de la primera edición, una versión nueva -, del más reciente al más antiguo, con sus botones (Abrir ubicación del archivo, por ejemplo); un punto en la campana mientras haya alguno sin leer. Un aviso que desactivaste («No volver a mostrar para este documento») ya no aparece, pero sigue listado aquí. Se conservan hasta que se cierra la aplicación.

Haz clic derecho en la barra de estado para elegir qué elementos muestra; en una ventana demasiado estrecha para todos, los que no caben pasan al menú «...» de la derecha.

---

## 3. Formato y atajos

En la edición visual, la sintaxis de Markdown que escribes se convierte en formato al instante: `## ` al principio de una línea crea un encabezado de nivel 2, `- ` empieza una lista, `> ` una cita, tres comillas invertidas un bloque de código y `$$` un bloque matemático.

**Arrastrar elementos de lista**: con el puntero sobre un elemento de lista, aparece un asa (⋮⋮) a su izquierda; sujeta el asa y arrastra el elemento hacia arriba o hacia abajo en su lista, junto con los elementos anidados en él; mientras arrastras, muévete a la derecha para ponerlo bajo el elemento de arriba, o a la izquierda para sacarlo un nivel. También puede ir a otra lista del documento (pasando párrafos y encabezados, o a una lista dentro de una cita), donde adopta la viñeta o la numeración de esa lista; si lo sueltas fuera de las listas, entre dos párrafos, se convierte en una lista propia de un solo elemento. Si lo sueltas justo al lado de una lista con el mismo marcador, se une a esa lista (al guardar, las dos se leerían como una sola de todos modos). Cerca del borde superior o inferior de la ventana, la página se desplaza, más rápido cuanto más cerca del borde estés. Una línea indica dónde caerá y a qué nivel (fuera de las listas, la línea empieza en el borde izquierdo del texto); Esc cancela el arrastre, y un solo Ctrl+Z deshace un movimiento, dejando ambas listas como estaban.

**Tablas**: selecciona varias celdas arrastrando y luego Ctrl+C / Ctrl+X las copia o las corta; pegar sobre celdas seleccionadas (filas y columnas copiadas de Excel, por ejemplo) las rellena celda por celda. Ctrl+A en una celda selecciona primero el texto de esa celda.

**Negrita, cursiva y los demás formatos** (igual en el menú contextual, el menú **Formato** y los atajos):

- En una palabra con varios formatos (`***negrita cursiva***`, `<u>**negrita**</u>`), cada uno aparece pulsado, y el que pulses se quita, sea interior o exterior, dejando los demás. Lo mismo si también están seleccionadas las marcas ocultas (con Ctrl+A, por ejemplo).
- Sin nada seleccionado, solo con el cursor, Negrita (y también Cursiva, Subrayado, Tachado, Código en línea y similares) no inserta nada en el documento: el botón aparece pulsado y lo siguiente que escribas tendrá ese formato, como en Word; si lo pulsas de nuevo o mueves el cursor, se descarta. Un solo Ctrl+Z quita lo escrito junto con su formato.
- Enter (o Shift+Enter) al final de un formato HTML como `<u>…</u>`, `<sub>` o `<sup>` deja la etiqueta de cierre con el texto en su línea; la línea nueva queda sin formato.

| Acción | Atajo |
|---|---|
| Título 1–6 / Párrafo | Ctrl+1 … Ctrl+6 / Ctrl+0 |
| Aumentar / disminuir nivel de título | Ctrl+= / Ctrl+- |
| Negrita / cursiva / subrayado | Ctrl+B / Ctrl+I / Ctrl+U |
| Tachado | Alt+Shift+5 |
| Código en línea | Ctrl+Shift+` |
| Enlace / imagen | Ctrl+K / Ctrl+Shift+I |
| Borrar formato | Ctrl+\ |
| Lista numerada / viñetas / lista de tareas | Ctrl+Shift+[ / Ctrl+Shift+] / Ctrl+Shift+X |
| Cita / bloque de código / bloque matemático / tabla | Ctrl+Shift+Q / Ctrl+Shift+K / Ctrl+Shift+M / Ctrl+Shift+T |
| Insertar párrafo antes / después | Ctrl+Shift+Enter / Ctrl+Enter |
| Tabla: añadir una fila debajo / salto de línea en una celda / salir de la tabla | Enter / Shift+Enter o Alt+Enter / Ctrl+Enter |
| Buscar / reemplazar / buscar siguiente | Ctrl+F / Ctrl+H / F3 |
| Reemplazar la coincidencia actual / reemplazar todo | Ctrl+Shift+1 / Ctrl+Alt+Enter |
| Poner o quitar marca / marca siguiente / marca anterior | Ctrl+F2 / F2 / Shift+F2 |
| Pegar como texto sin formato | Ctrl+Shift+V |
| Acercar / alejar / restablecer zoom | Ctrl+Shift+= / Ctrl+Shift+- / Ctrl+Shift+0 (Ctrl+rueda también hace zoom) |
| Última pestaña usada / pestaña 1–9 | Alt+0 / Alt+1 … Alt+9 |
| Imprimir | Alt+Shift+P |

Puedes cambiar todos los atajos en **Configuración → General → Métodos abreviados**. Para ir a una pestaña por su posición, solo eliges las teclas modificadoras; los dígitos son siempre 1–9.

El último grupo de la página de atajos es **Teclas de edición (no se recomienda cambiarlas)**: aumentar sangría / celda siguiente de la tabla (Tab), reducir sangría / celda anterior de la tabla (Shift+Tab), salto de línea dentro de un párrafo (Shift+Enter), salto de línea en una celda de tabla (Alt+Enter), ir al principio / final del documento (Ctrl+Home / Ctrl+End), cerrar la barra de búsqueda, un cuadro de diálogo o un panel (Esc), vista previa de la imagen seleccionada (Space), abrir un enlace (Ctrl+clic al editar; solo eliges las teclas modificadoras que se mantienen pulsadas al hacer clic, y en el modo lectura un clic normal lo abre) y salir de una tabla (Ctrl+Enter; la misma tecla que **Insertar párrafo después** de forma predeterminada, y cambiar una deja la otra como estaba). También puedes cambiarlas, incluso a una sola tecla sin modificadores; el selector avisa entonces «Esta tecla se usa a menudo al editar. Cambiarla puede entrar en conflicto con tus costumbres o con otros programas.» y aun así te deja confirmar; **Restaurar valor predeterminado** en el selector devuelve la tecla original (todos los atajos lo tienen). Una vez que deshacer, rehacer, seleccionar todo y similares tienen otras teclas, los antiguos Ctrl+Z, Ctrl+Y y Ctrl+A dejan de hacer nada.

**Buscar en el documento**: la barra de búsqueda muestra en qué coincidencia estás y cuántas hay. Su botón «Mostrar todos los resultados» abre la página Buscar en el documento de la barra lateral: el número de coincidencias y el texto que rodea a cada una (hasta 500; si hay más, te pide que sigas escribiendo). Haz clic en una, o elígela con las teclas de flecha y pulsa Enter, para ir a ella con la coincidencia seleccionada. El botón de cerrar de la página devuelve la barra lateral a la página en la que estaba (o la vuelve a cerrar si estaba cerrada); al cerrar la barra de búsqueda, también se cierra la página.

**Solo en la selección**: con el botón «Solo en la selección» activado en la barra de búsqueda, el recuento, anterior/siguiente, Reemplazar y Reemplazar todo solo actúan dentro del texto que estaba seleccionado al activarlo (se muestra con un fondo tenue y puede abarcar varios párrafos, elementos de lista y celdas de tabla), y el rango crece o se reduce con el texto reemplazado. Si seleccionas varias líneas o un pasaje largo y pulsas Ctrl+F o Ctrl+H, se activa solo (la palabra del cuadro de búsqueda no cambia); sin nada seleccionado no se activa, y se desactiva al cerrar la barra de búsqueda. Reemplazar todo es un solo cambio en ambos modos: un Ctrl+Z lo deshace.

**Marcas**: los lugares a los que vuelves en un documento largo se pueden marcar, y con unas teclas pasas de uno a otro. Con el cursor en un párrafo (también un encabezado, un elemento de lista o un bloque de código), pulsa **Ctrl+F2**: aparece una pequeña cinta de marcador en el margen junto al bloque; púlsalo de nuevo para quitar la marca. **F2** va a la marca siguiente y **Shift+F2** a la anterior, dando la vuelta de la última a la primera; el cursor va a ese bloque y la página se desplaza hasta él. Los comandos están en **Editar → Marcas**, junto con **Borrar las marcas de este documento**. En el modo de código fuente, las marcas aparecen en los números de línea, y en el modo lectura F2 y Shift+F2 también saltan.

- Las marcas no se escriben en el archivo: el Markdown no cambia en absoluto. Se guardan en los datos de la aplicación en este equipo, según la ruta del archivo, así que siguen ahí cuando vuelves a abrir el documento. Cambiarle el nombre o moverlo en la barra lateral, o **Guardar como**, se las lleva consigo.
- Mientras editas, una marca se queda con su bloque (aunque se añadan o quiten párrafos por encima, o cambie su propio texto). Si el archivo se modificó en otro lugar, sus marcas se vuelven a encontrar por su texto al abrirlo, y una marca cuyo texto ya no está se descarta.
- Un documento nuevo que nunca se ha guardado también puede tener marcas, que se conservan al guardarlo; pero si cambias a otra pestaña y vuelves antes de guardar, se pierden.

El menú **Párrafo** también permite insertar gráficos (Diagrama de flujo, Diagrama de secuencia, Mermaid, Diagrama PlantUML, Gráfico Vega), notas al pie, una línea horizontal, metadatos YAML (front matter) y más.

**Bloques plegables (`<details>`)**: escritos como los escribe GitHub - `<details>`, una línea `<summary>Título</summary>`, una línea en blanco, el Markdown que contiene, una línea en blanco, `</details>` -, se muestran como un bloque que se abre y se cierra, y las listas, citas, código, tablas e imágenes que contiene se muestran y se editan como en cualquier otro sitio.

- **Abrir y cerrar**: haz clic en su título o en el triángulo de su izquierda. Eso cambia cómo se muestra, no el archivo; uno escrito como `<details open>` se muestra abierto.
- **Cambiarle el nombre**: haz doble clic en el título. Enter en el título no crea un salto de línea: abre el bloque y pone el cursor dentro.
- **Crear uno**: **Párrafo > Bloque plegable** pone el párrafo en el que está el cursor (o los seleccionados) en un bloque nuevo, con el cursor en su título vacío para que le pongas nombre; o escribe `<details>` en una línea vacía y pulsa Enter. **Párrafo > Bloque plegable** de nuevo dentro de uno, o Backspace al principio de su título, lo deshace y deja su contenido en su sitio.
- **Lo demás**: las teclas de flecha se detienen solo en el título de un bloque cerrado; una búsqueda, el esquema o un deshacer que llega a un bloque cerrado lo abre; el esquema también lista los encabezados de dentro de los bloques. Un bloque copiado, o uno copiado de una página web (de GitHub), vuelve a ser un bloque al pegarlo. Al exportar a HTML, cada uno se conserva como lo tiene el archivo; a PDF, como imagen o al imprimir, todos aparecen abiertos; a Word (Pro), el título es un párrafo en negrita seguido del contenido del bloque.
- Se guarda tal como se escribió: si lo abres y lo vuelves a guardar, el archivo no cambia. Solo se reconoce esa forma; un `<details>` con otros atributos (un `class`, por ejemplo) o sin una línea `</details>` propia se muestra como un bloque HTML, como antes. Para tenerlos como antes, desactiva **Configuración > Editor > Bloques `<details>` plegables**.

Los diagramas PlantUML no se dibujan a menos que actives **Configuración → Editor → Dibujar diagramas PlantUML**, que envía el código del diagrama a plantuml.com para dibujarlo. Pon la dirección de un servidor propio en **Servidor PlantUML**, justo debajo, y el código de los diagramas no saldrá de tus manos.

Los diagramas Mermaid los dibuja Pele: mucho más rápido (alrededor de un milisegundo cada uno), con más tipos de diagrama (agentflow y usecase, por ejemplo) y coloreados según el tema. Elige **Mermaid** en **Configuración → Editor → Dibujar diagramas Mermaid con** para que los dibuje Mermaid, con la disposición que usa el propio Mermaid. Las exportaciones y el botón de copiar usan el que elijas.

---

## 4. Imágenes

### 4.1 Formas de insertar una imagen

| Método | Cómo |
|---|---|
| Pegar una captura de pantalla | Una imagen en el portapapeles (de una herramienta de capturas, del «Copiar imagen» de un navegador, etc.): pulsa Ctrl+V |
| Pegar un archivo de imagen | Copia el archivo de imagen en el Explorador de archivos y luego pulsa Ctrl+V |
| Arrastrarla | Arrastra archivos de imagen a la ventana; si arrastras varios a la vez, cada uno va en su propio párrafo, en orden, y un solo deshacer los quita todos |
| Menú | Formato → Imagen (Ctrl+Shift+I); en el cuadro de diálogo «Editar imagen», escribe una ruta o haz clic en «Examinar...» (puedes elegir varios archivos) |
| A mano | Escribe `![说明文字](路径)` |

Formatos de imagen admitidos: `.png .jpg .jpeg .gif .svg .webp .jfif`.

### 4.2 Qué ocurre con una imagen al insertarla

Abre **Configuración → Imagen → Acción de inserción de imágenes**. Las imágenes se dividen en tres tipos, y para cada uno eliges una acción distinta:

- **Imagen del portapapeles**: capturas de pantalla y similares; no archivos de imagen copiados ni imágenes web
- **Imagen local**: archivos de imagen de tu equipo (pegados, arrastrados o elegidos en un cuadro de diálogo)
- **Imagen web**: direcciones de imagen que empiezan por `http(s)://`

| Acción | Imagen del portapapeles | Imagen local | Imagen web |
|---|---|---|---|
| **Ninguna acción** (predeterminada) | Se guarda como PNG en el «Directorio raíz de imágenes predeterminado»; el documento recibe una ruta absoluta (`file:///...`) | El documento apunta al archivo original | El documento apunta a la dirección web |
| **Copiar a ruta** | Se guarda como PNG en la carpeta que elijas | Va una copia a la carpeta que elijas | Se descarga en la carpeta que elijas |
| **Subir imagen** | Se sube a tu servicio de alojamiento de imágenes; el documento recibe la dirección web | Se sube; el documento recibe la dirección web | Se descarga y luego se sube; el documento recibe la dirección web |

Al elegir «Copiar a ruta», aparece debajo un cuadro para la carpeta; el valor predeterminado es `./images`. Una ruta relativa es relativa a **la carpeta en la que está el documento**. Puedes usar estas variables:

| Variable | Significado | Ejemplo (documento `D:\笔记\周报.md`, fecha 2026-10-07) |
|---|---|---|
| `${filename}` | Nombre del archivo del documento sin la extensión | `周报` |
| `${filedir}` | Carpeta en la que está el documento | `D:\笔记` |
| `${year}` `${month}` `${day}` | Año, mes y día de hoy | `2026` `10` `07` |

**Ejemplos:**

| Carpeta configurada | Las imágenes van a | Se escribe en el documento como |
|---|---|---|
| `./images` | `D:\笔记\images\` | `![](./images/截图.png)` |
| `./${filename}.assets` | `D:\笔记\周报.assets\` | `![](./周报.assets/截图.png)` |
| `./images/${year}-${month}` | `D:\笔记\images\2026-10\` | `![](./images/2026-10/截图.png)` |
| `D:\图库\${year}` | `D:\图库\2026\` | Ruta absoluta |

`./${filename}.assets` sigue la convención de Typora: una carpeta de imágenes por documento. Cuando muevas el documento, mueve la carpeta con él.

**Otras opciones relacionadas** (en la misma página):

- **Directorio raíz de imágenes predeterminado**: se usa como base de las rutas relativas mientras el documento aún no se ha guardado; las imágenes del portapapeles también van aquí cuando su acción es «Ninguna acción». El valor predeterminado es `Imágenes\Typedown`.
- **Priorizar el uso de ruta relativa**: cuando la acción para las imágenes locales es «Ninguna acción», las rutas absolutas se reescriben como relativas al documento. Útil cuando las imágenes y los documentos están en la misma carpeta, que mueves entera o guardas en Git.
- **Agregar "./" antes de una ruta relativa**: pone `./` delante de las rutas relativas de la opción anterior.

> Los espacios de una ruta se escriben como `%20`; los caracteres no ASCII, como el chino, se mantienen tal cual, por ejemplo `![](./images/我的%20截图.png)`.

### 4.3 Configuraciones recomendadas

**Notas guardadas en local o en una carpeta sincronizada (OneDrive, Nutstore, etc.)**: las imágenes viajan con el documento.

- Imagen del portapapeles: Copiar a ruta, `./${filename}.assets`
- Imagen local: Copiar a ruta, `./${filename}.assets`
- Imagen web: Ninguna acción

**Blogs o publicación en línea**: pon todas las imágenes en un servicio de alojamiento de imágenes (consulta la sección 5).

- Elige «Subir imagen» para los tres tipos
- O escribe como en la configuración anterior y, antes de publicar, usa **Archivo → Subir imágenes locales** para subirlo todo de una vez

### 4.4 El menú contextual de una imagen

Haz clic derecho en una imagen → **Imagen**:

| Elemento del menú | Qué hace |
|---|---|
| Guardar imagen como... | Guarda una copia; el documento no cambia |
| Copiar y actualizar la referencia... | La copia al lugar que elijas, **y el documento pasa a apuntar a la nueva ubicación** |
| Mover y actualizar la referencia... | Igual que el anterior, y además elimina el archivo original (solo imágenes locales) |
| Subir imagen | Elige una configuración de subida; sube esta imagen y sustituye su dirección por la dirección web |
| Abrir ubicación de la imagen | Abre la carpeta de la imagen en el Explorador de archivos (solo imágenes locales) |
| Eliminar archivo de imagen... | Elimina el archivo de imagen y quita la imagen del documento (solo imágenes locales) |

En el modo lectura solo están disponibles **Guardar imagen como** y **Abrir ubicación de la imagen**; los elementos que cambian el documento o los archivos no.

Al hacer clic en una imagen aparece una barra de herramientas flotante: Editar, En línea / Alinear a la izquierda / Centrar / Alinear a la derecha, Zoom (25 %–200 %) y Eliminar. La alineación y el zoom escriben la imagen como una etiqueta `<img>`. Con una imagen seleccionada, también puedes arrastrar el pequeño cuadrado de su esquina inferior derecha para cambiar su tamaño libremente (mantiene sus proporciones y se escribe como el mismo zoom).

---

## 5. Subida de imágenes

### 5.1 Configuración en tres pasos

1. **Configuración → Imagen → Configuraciones de subida de imágenes → Agregar**: ponle un nombre y elige un método de subida
2. Rellena los parámetros en la página de la configuración y luego haz clic en **Probar subida → Seleccionar archivo** y elige una imagen para probarla. Si funciona, se muestra la dirección subida. (Cuando el interruptor «Activar» de la parte superior de la página de la configuración está desactivado, la configuración no aparece en los menús de subida)
3. De vuelta en **Configuración → Imagen**, elige esta configuración en **Subir con**

A partir de entonces:

- Las imágenes cuya acción de inserción es «Subir imagen» se suben al insertarlas
- **Archivo → Subir imágenes locales** sube de una vez todas las imágenes locales del documento actual
- Clic derecho en una imagen → Imagen → Subir imagen sube solo esa

Hay tres métodos de subida disponibles: **S3 / R2 / OSS / COS** (almacenamiento de objetos compatible con S3), **WebDAV** (un NAS, Nextcloud, etc.) y **PowerShell** (tu propio script, que puede comunicarse con cualquier servicio de alojamiento de imágenes). S3 y WebDAV pueden usar una cuenta guardada en **Configuración → Almacenamiento en la nube**: la misma cuenta sirve para subir imágenes y para Enviar al teléfono, y su contraseña o sus claves se guardan cifradas en este PC y solo tu cuenta de Windows puede leerlas.

### 5.2 S3 / R2 / OSS / COS

Para almacenamiento de objetos con una API de S3: Cloudflare R2, Amazon S3, Alibaba Cloud OSS, Tencent Cloud COS, MinIO, etc.

**Almacenamiento en la nube**, en la parte superior de la página de la configuración, elige la cuenta que usa esta subida:

- Una conexión S3 guardada en **Configuración → Almacenamiento en la nube**: el Endpoint, la Region, las claves de acceso y la opción de estilo de ruta son los de la conexión; la página solo pide **Bucket**, **Carpeta en el bucket** y **URL pública**
- «La configuración propia de esta subida (abajo)»: rellena todos los campos de abajo, como antes
- **Agregar almacenamiento en la nube…** abre **Configuración → Almacenamiento en la nube**; una vez añadido uno, haz clic en **Volver a la subida de imágenes** en la parte superior de esa página y quedará elegida la conexión que añadiste

La primera vez que se inicia una versión con Almacenamiento en la nube, cada configuración de subida S3 que esté completa se convierte en una conexión guardada (con el nombre de la configuración y su clave secreta guardada en este PC, cifrada para tu cuenta de Windows) y la usa a partir de entonces; sus propios campos se conservan, así que si vuelves a una versión anterior, la subida sigue funcionando. Si la misma cuenta ya está guardada, se usa esa en lugar de crear una segunda. Una configuración cuyo Endpoint es una dirección `http://` sin cifrar en internet (ni https ni de la red local) no se convierte y conserva sus propios campos.

| Campo | Descripción |
|---|---|
| Endpoint | Dirección del servicio; si no pones `https://`, se añade |
| Region | Región; vacía significa `us-east-1`; para R2 escribe `auto` |
| Bucket | Nombre del bucket |
| Access Key ID / Secret Access Key | Claves de acceso. La secreta se guarda cifrada con tu cuenta de Windows, nunca en texto sin cifrar |
| Direcciones de estilo de ruta | Actívalo para MinIO y algunos proveedores |
| Carpeta en el bucket | Por ejemplo `images/${year}/${month}`; las mismas variables que en 4.2; vacía pone los archivos en la raíz del bucket |
| URL pública | El dominio con el que se ven las imágenes, por ejemplo `https://img.example.com`; vacía usa la dirección del Endpoint |

Los archivos subidos se llaman `原文件名-8位哈希.扩展名` (nombre original, un hash de 8 caracteres, la extensión), por ejemplo `截图-3fa2c91b.png`; una captura de pantalla pegada se llama `image-哈希.png` (`image-` más el hash). La misma imagen recibe siempre el mismo nombre, así que nunca se sube varias veces.

**Ejemplo: Cloudflare R2**

| Campo | Valor |
|---|---|
| Endpoint | `https://<账户ID>.r2.cloudflarestorage.com` |
| Region | `auto` |
| Bucket | `blog-images` |
| Access Key ID / Secret | Créalas en R2 → Manage R2 API Tokens, con el permiso «Object Read & Write» |
| Carpeta en el bucket | `images/${year}/${month}` |
| URL pública | El dominio personalizado vinculado al bucket, o `https://pub-xxxx.r2.dev` tras activar el acceso público |

Después de insertar `截图.png`, el documento contiene:
`![截图](https://img.example.com/images/2026/10/截图-3fa2c91b.png)`

**Ejemplo: Tencent Cloud COS**

| Campo | Valor |
|---|---|
| Endpoint | `https://cos.ap-guangzhou.myqcloud.com` (usa la región del bucket) |
| Region | `ap-guangzhou` |
| Bucket | El nombre completo del bucket, por ejemplo `blog-1250000000` |
| URL pública | El dominio CDN vinculado, o `https://blog-1250000000.cos.ap-guangzhou.myqcloud.com` |

**Ejemplo: MinIO (alojado por ti)**

| Campo | Valor |
|---|---|
| Endpoint | `http://192.168.1.10:9000` |
| Region | Déjalo vacío |
| Direcciones de estilo de ruta | Activado |
| URL pública | Déjalo vacío, o el dominio de tu proxy inverso |

> El bucket debe permitir el acceso público de lectura; si no, otras personas no verán las imágenes de tu documento. Para el formato exacto del Endpoint y la Region, sigue la documentación de compatibilidad con S3 de tu proveedor.

### 5.3 WebDAV

Sube las imágenes a una conexión WebDAV guardada en **Configuración → Almacenamiento en la nube** (un NAS Synology u otro, Nextcloud, Jianguoyun, etc.).

| Campo | Descripción |
|---|---|
| Almacenamiento en la nube | Una conexión WebDAV guardada; si aún no tienes ninguna, haz clic en **Agregar almacenamiento en la nube…**, añade una y luego haz clic en **Volver a la subida de imágenes** |
| Carpeta para las imágenes | La carpeta bajo la dirección de la conexión, por ejemplo `images/${year}/${month}`; las mismas variables que en 4.2; las carpetas que falten se crean |
| URL pública | **Obligatoria.** Una dirección donde estos archivos se puedan leer sin iniciar sesión, por ejemplo `https://img.example.com/` |

**Por qué la URL pública es obligatoria**: WebDAV pide un usuario y una contraseña para leer un archivo, pero el editor, tus otros dispositivos y tus lectores abren las imágenes sin tu contraseña de WebDAV, así que una imagen enlazada a la dirección WebDAV no se vería (y Typedown nunca escribe la contraseña en el documento). Escribe una dirección que sirva los mismos archivos sin iniciar sesión, como un sitio de Web Station en el NAS que apunte a la misma carpeta, o un proxy inverso que permita la lectura anónima (cada archivo debe abrirse en dirección + carpeta + nombre de archivo; un enlace para compartir con token, como los que crea Nextcloud, no sirve). El enlace del documento es **URL pública + carpeta para las imágenes + nombre de archivo**; la URL pública corresponde a la dirección de la propia conexión (no a la carpeta para las imágenes).

**Ejemplo**: dirección de la conexión `https://nas.example.com:5006/photo/`, carpeta para las imágenes `blog/${year}`, URL pública `https://img.example.com/` (un sitio web cuya raíz es la carpeta compartida photo del NAS). Después de insertar `截图.png`, el archivo está en `https://nas.example.com:5006/photo/blog/2026/截图-3fa2c91b.png` y el documento tiene `![截图](https://img.example.com/blog/2026/截图-3fa2c91b.png)`.

Los archivos se nombran como en S3 (nombre original, un hash de 8 caracteres, la extensión). Cuando el servidor responde 503 o 429 (demasiadas solicitudes, como el límite de Jianguoyun para las cuentas gratuitas), el mensaje lo indica junto con cuánto hay que esperar, y no se le envía ninguna solicitud hasta entonces.

### 5.4 Script de PowerShell

El script define una función `Upload-Image`. Typedown la llama para cada imagen que sube, pasándole la ruta completa de la imagen; **la última línea que emite la función** es la dirección de la imagen.

```powershell
# Upload file and return URL
function Upload-Image($FilePath)
{
    return $FilePath
}
```

Conviene saber:

- Se ejecuta en Windows PowerShell 5.1 (`powershell.exe`), que viene con Windows, no en PowerShell 7
- Cada imagen tiene como máximo 60 segundos; superar ese tiempo cuenta como un fallo
- Solo se toma como dirección la última línea no vacía de la salida; lo que se imprima antes se ignora
- Para informar de un error, haz que el script lance una excepción (`throw "..."`); el mensaje aparece en el cuadro de diálogo de error
- Usa **Importar desde archivo / Guardar en archivo** para gestionar el script

**Ejemplo 1: línea de comandos de PicGo**

Primero instala [Node.js](https://nodejs.org/), luego ejecuta `npm install picgo -g` para instalar la versión de línea de comandos de PicGo (PicGo-Core) y configura tu servicio de alojamiento de imágenes con `picgo set uploader`. La **aplicación de escritorio** de PicGo no incluye el comando `picgo`, así que este ejemplo no funciona con ella tal cual.

```powershell
function Upload-Image($FilePath)
{
    $out = picgo upload "$FilePath" 2>&1 | Out-String
    $url = ($out -split "`r?`n" | Where-Object { $_ -match '^https?://' } | Select-Object -Last 1)
    if (-not $url) { throw "PicGo 没有返回网址：$out" }
    $url.Trim()
}
```

**Ejemplo 2: la API HTTP de un servicio de alojamiento de imágenes propio** (aquí, una API que devuelve el JSON `{"url": "..."}`)

`curl.exe` viene con Windows 10 (1803 y posteriores) y Windows 11; no hay que instalar nada. Ten en cuenta que debes escribir `curl.exe`: en PowerShell, `curl` a secas es otro comando. Sustituye `YOUR_TOKEN` por el token que te dio tu servicio de alojamiento de imágenes.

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

**Ejemplo 3: copiar a la carpeta de un sitio web o a una carpeta sincronizada**

Solo usa comandos integrados de PowerShell; no hay que instalar nada.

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

**Ejemplo 4: rclone (funciona con decenas de unidades en la nube y servicios de almacenamiento)**

Primero descarga rclone de [rclone.org](https://rclone.org/downloads/), ponlo en tu PATH y usa `rclone config` para configurar un remoto llamado `myremote`.

```powershell
function Upload-Image($FilePath)
{
    $name = [IO.Path]::GetFileName($FilePath)
    rclone copyto "$FilePath" "myremote:images/$name" 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "rclone 上传失败" }
    "https://img.example.com/images/$name"
}
```

### 5.5 Archivo → Subir imágenes locales

Sube todas las **imágenes locales** del documento actual y sustituye su dirección en el documento por la dirección web:

- Abarca `![](...)`, las imágenes de estilo referencia y `<img src="...">`; las direcciones web, las imágenes `data:` y todo lo que esté dentro de bloques de código no se tocan
- Un archivo que aparece varias veces en el documento se sube una sola vez
- La sustitución se hace en un solo paso, así que **un solo deshacer (Ctrl+Z) recupera todas las rutas locales**
- Las imágenes que no se pueden subir se quedan como estaban, y los motivos se listan al final

**Historial de subidas**: una imagen ya subida con la misma configuración no se vuelve a subir; se usa su dirección anterior. Si eliminas archivos de tu servicio de alojamiento de imágenes, ve a **Configuración → Imagen → Historial de subidas** y haz clic en «Borrar» para que se vuelvan a subir la próxima vez.

Cuando usas **Compartir en HedgeDoc** con un documento que tiene imágenes locales, Typedown pregunta primero si quieres subirlas: los lectores de la nota no pueden ver los archivos de tu equipo.

---

## 6. Temas

Cambia de tema en **Ver → Tema**: Claro, Oscuro, Negro (OLED), además de varias combinaciones de colores integradas (Sepia, Solarized Light, Solarized Dark, Nord, Dracula, Gruvbox Dark).

**Temas personalizados**:

- **Ver → Tema → Tema personalizado…** abre el diseñador de temas; ajusta los colores y exporta el CSS
- Pon el archivo CSS en la carpeta de temas (en las versiones de instalador y portátil es `文档\Typedown\themes\`, es decir, `Documentos\Typedown\themes\`; la versión de la Store la guarda en sus datos de aplicación, en `LocalState\themes\`; **Configuración → Apariencia → Abrir la carpeta de temas** la abre directamente) y luego haz clic en **Ver → Tema → Recargar temas**: el tema nuevo aparece en el menú
- El color de acento definido en un tema también se usa para las marcas de selección del esquema y del árbol de archivos, y para los interruptores, botones y casillas de la configuración y de los cuadros de diálogo; un tema sin color de acento usa el color de acento de Windows

---

## 7. Exportar, imprimir y compartir

- **Archivo → Exportar**: HTML, PDF (con marcadores), texto sin formato. Los formatos y las opciones de exportación se configuran en **Configuración → Exportar**. Al terminar una exportación, la ventana indica dónde se guardó, con **Abrir** y **Abrir ubicación del archivo**; **Configuración → Exportar → Después de exportar** puede abrir en su lugar el archivo o su carpeta
- **Archivo → Imprimir**: Alt+Shift+P
- **Archivo → Compartir en HedgeDoc…**: publica el documento en un servidor HedgeDoc y te da un enlace

### 7.1 Enviar al teléfono

Lee en tu teléfono el documento que estás editando: en el PC elige **Archivo → Exportar → Enviar al teléfono** (o el icono del teléfono en la barra de estado), y la aplicación Typeleaf Markdown del teléfono lo recibe. Las fórmulas y los diagramas se componen en el PC antes de enviarse, así que el teléfono los muestra sin conexión.

- **Varios a la vez**: arrastra documentos desde el Explorador de archivos o la barra lateral al área de edición y suéltalos en la franja **Enviar al teléfono** de su parte inferior, o selecciona varios en la barra lateral y, con clic derecho, elige **Enviar n documentos al teléfono…**. Primero una tarjeta te lo pregunta; luego se envían uno a uno en segundo plano.
- **Agregar un teléfono**: **Archivo → Exportar → Lectura en el teléfono…** muestra un código QR; escanéalo con la aplicación del teléfono. Si el teléfono no puede escanearlo, elige **¿No puedes escanear? Usa un código de vinculación** y escribe las 8 letras en el teléfono. El código QR se oculta al cabo de un minuto más o menos y funciona una sola vez, durante 10 minutos.
- **Cifrado**: los documentos se cifran en el PC y pasan por el servidor de retransmisión de Typeleaf, que solo guarda texto cifrado y lo elimina en cuanto todos los teléfonos lo tienen, como mucho al cabo de 15 días.
- **Antes del primer envío**: el servidor de retransmisión lo gestiona Typeleaf (una versión de esta aplicación publicada en Microsoft Store) y es gratuito dentro de sus límites, pero no se garantiza ni su disponibilidad ni su fiabilidad; también puedes enviar a través de tu propio almacenamiento WebDAV o S3 (sin los límites del servidor de retransmisión): en **Lectura en el teléfono…**, en «Adónde van los documentos», haz clic en **Cambiar…**. La primera vez, la aplicación te lo indica y solo se conecta cuando eliges **Activar**.
- **Varias versiones en un mismo PC** (Typedown y Typeleaf, o la del instalador y la de la Store): cada una tiene su propio buzón y sus propias vinculaciones, independientes de las demás; el mismo teléfono puede añadir cada una y las muestra como PC distintos.
- **Desactivarlo**: desactivar **Configuración → Exportar → Enviar al teléfono** oculta todos los accesos (los menús, los menús de pestaña y de archivo, el icono de la barra de estado); entonces no se envía nada al servidor de retransmisión.
- **Quitar un teléfono**: elige **Quitar** junto a él en **Lectura en el teléfono…**. La clave cambia entonces: un teléfono quitado no puede leer nada de lo que se envíe después.

Cómo instalar la aplicación del teléfono, cómo funcionan el envío y la recepción, límites y solución de problemas: [Guía de Enviar al teléfono](user-guide.phone.es.md).

---

## 8. Carpetas remotas (WebDAV / S3)

Explora, abre y guarda los archivos Markdown de un NAS, Jianguoyun, Nextcloud o un almacenamiento compatible con S3 (R2, OSS, COS, MinIO y otros) directamente en la barra lateral.

### 8.1 Agregar una carpeta remota

1. Haz clic en la flecha junto al nombre de la carpeta, en la parte superior de la barra lateral, y elige **Agregar carpeta remota…**.
2. ¿Aún no has guardado ninguna conexión? El cuadro de diálogo solo tiene **Nueva conexión…**: escribe la dirección del servidor, el nombre de usuario y la contraseña, elige **Probar conexión** y después **Guardar**; vuelves al cuadro de diálogo con esa conexión elegida.
3. Elige la conexión (y, en S3, el bucket) y haz clic en una carpeta para entrar en ella; **Agregar** usa la carpeta que se muestra encima de la lista. Revisa el nombre que mostrará la barra lateral y elige **Agregar**. Al agregarla se comprueba si el servidor puede impedir que dos dispositivos sobrescriban los cambios del otro.
4. La carpeta se abre en la barra lateral.

Cuando algo lo impide, el mensaje trae el botón que lo resuelve: **Editar conexión…** (una contraseña o una dirección incorrectas) o **Reintentar** (el servidor no respondió). Una carpeta que se puede leer pero no escribir también se puede agregar: el botón pasa a ser **Agregar como solo lectura**. En **Configuración → Almacenamiento en la nube**, cada conexión tiene además **Agregar una carpeta a la barra lateral…**.

A partir de entonces aparece en ese menú junto a las carpetas recientes: un clic lleva la barra lateral a ella; con clic derecho, **Quitar de la lista** (los archivos del servidor no se tocan). **Configuración → Almacenamiento en la nube** también muestra las carpetas remotas de cada conexión.

### 8.2 Explorar

- Una carpeta se lista al abrirla, un nivel cada vez; «Cargando…» solo aparece si tarda más de un segundo, y al cerrar la carpeta se detiene.
- Nada se actualiza por temporizador: el botón de actualizar de la parte superior de la barra lateral, o F5, vuelve a listar los niveles abiertos; cuando la ventana vuelve al primer plano, se vuelven a listar los niveles que llevan más de 2 minutos sin listarse.
- Un nivel de más de 1000 elementos muestra primero 1000; **Mostrar … más**, al final, muestra el resto.
- Cuando no se puede conectar con el servidor, se conserva la última lista, que indica cuándo se obtuvo; haz clic en esa línea para reintentarlo. Tras reiniciar sin red, sigues viendo la última lista y puedes abrir los archivos que ya descargaste.

### 8.3 Abrir y guardar

- Haz clic o doble clic para abrir, como con los archivos locales. El archivo se descarga en una copia de trabajo en este PC; las imágenes que el documento cita con una ruta relativa se descargan con él.
- Guardar siempre guarda primero en este PC y sube el archivo en segundo plano: **Ctrl+S** lo sube al instante; con el guardado automático activado, la subida llega 3 segundos después de que dejes de escribir, y como mucho cada 30 segundos para el mismo documento. Sigues editando mientras se sube; nada espera a la red.
- Una pequeña insignia de nube delante del nombre de una pestaña indica un documento remoto (el botón de carpeta de la barra lateral también la lleva); ↑, una subida pendiente o en curso; !, algo que requiere tu atención. La barra de estado indica «Guardado en X · hora», «Guardado en este equipo, pendiente de subir (motivo)», etc.; haz clic en ella para reintentarlo.
- Cuando no se puede conectar con el servidor, el texto se queda en este PC y se sube más tarde por sí solo; al salir se espera como mucho 5 segundos más, y lo que quede se sube en el siguiente inicio.
- Cuando otra persona (u otro dispositivo) ha cambiado el archivo en el servidor, se te pregunta: **Conservar la mía** o **Recargar**; la versión que no conserves va a la carpeta Kept, y tras recargar, Ctrl+Z recupera tus cambios. Si no cambiaste nada, la versión más reciente del servidor se carga sola; con **Recargar automáticamente ante cambios externos** desactivado en Configuración, un aviso indica que la hay y ofrece **Recargar**.
- **Archivo → Guardar como remoto…** guarda el documento actual en una carpeta remota (si aún no hay ninguna, primero ofrece **Agregar carpeta remota…**).

### 8.4 Archivos y búsqueda

- Haz clic derecho en una carpeta remota para Nuevo archivo, Nueva carpeta, Cambiar nombre y Eliminar (se elimina en el servidor, no va a la Papelera de reciclaje; antes se guarda en Kept la copia de este PC). Un archivo tiene además **Descargar una copia…** y **Copiar dirección remota** (no incluye la contraseña).
- Arrastrar un archivo remoto a otra carpeta de la misma ubicación lo mueve; arrastrar archivos desde el Explorador de archivos a una carpeta remota sube copias y, si ya hay uno con ese nombre, pregunta qué hacer (Reemplazar, Conservar ambos u Omitir).
- La búsqueda de la barra lateral también funciona en carpetas remotas: los nombres de archivo se buscan también en las carpetas que aún no has abierto (como mucho 200 carpetas, y puedes detenerla); el contenido solo se busca en los archivos ya descargados, hasta que eliges **Buscar en el contenido de toda la carpeta remota…**, que descarga el resto para buscar en ellos y, si son muchos, te dice antes aproximadamente cuánto supone.
- **Apertura rápida** (Ctrl+P) en una carpeta remota ofrece sus archivos de las carpetas ya abiertas, sin volver a consultar al servidor.

---

## 9. Preguntas frecuentes

**Las imágenes no se muestran**

- Imágenes locales: comprueba que la ruta es correcta respecto a la carpeta del documento; mientras el documento no se ha guardado, las rutas relativas se basan en el «Directorio raíz de imágenes predeterminado»
- Imágenes web: comprueba que la dirección se abre en un navegador

**La subida de imágenes falla**

- Prueba primero **Probar subida** en la página de la configuración y lee el mensaje de error
- Asegúrate de que el interruptor «Activar» de la configuración está activado y de que está elegida en **Configuración → Imagen → Subir con**
- S3: comprueba el Endpoint, la Region, los permisos de las claves y la lectura pública del bucket; con una conexión guardada, usa **Editar → Probar conexión** en **Configuración → Almacenamiento en la nube**
- WebDAV: si dice que no se encontró la carpeta, comprueba que la dirección de la conexión termina con el nombre de la carpeta compartida y `/` (por ejemplo `https://nas:5006/share/`); si el servidor está rechazando solicitudes por ahora, vuelve a intentarlo pasado el tiempo que indica
- Si dice que el almacenamiento en la nube que usa esta subida ya no está guardado: la conexión se quitó en **Configuración → Almacenamiento en la nube**; elige otra en la configuración de subida
- PowerShell: asegúrate de que la última salida del script es la dirección; puedes ejecutar antes `Upload-Image 'C:\某张图片.png'` a mano en una ventana de PowerShell y mirar la salida

**Los documentos largos se abren despacio o se ven mal**

- Un documento largo se dibuja de forma progresiva: se abre en el lugar donde lo dejaste y el resto se dibuja en segundo plano. Si algo se ve mal mientras se abre, desactiva **Configuración → Editor → Dibujar documentos largos progresivamente** para dibujarlo todo de una vez
- **Predecir el diseño de los documentos largos (experimental)** (en la misma página): la barra de desplazamiento y los saltos desde el esquema son más precisos en los documentos largos

**Informar de un problema**

Usa las opciones de comentarios del menú **Ayuda** (también bajo el botón **Enviar comentarios** de **Configuración → Acerca de**). Incluye el número de versión y los pasos para reproducirlo: la versión está en la página **Configuración → Acerca de**; haz clic en **Abrir carpeta de registros** en esa página y adjunta el `debug.log` que hay en ella. El registro se queda en tu equipo y nunca se sube automáticamente.
