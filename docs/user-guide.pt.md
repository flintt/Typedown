# Guia do utilizador do Typedown

O Typedown é um editor de Markdown WYSIWYG para Windows: enquanto escreve, vê a página já formatada, e o que é guardado é um ficheiro de texto simples `.md` que qualquer editor consegue abrir.

Este guia diz respeito à versão 1.4. Os nomes dos menus e das definições são indicados tal como aparecem na interface em português; pode mudar o idioma da interface em **Definições → Geral**.

- [1. Início rápido](#1-início-rápido)
- [2. Quatro modos](#2-quatro-modos)
- [3. Formatação e atalhos](#3-formatação-e-atalhos)
- [4. Imagens](#4-imagens)
- [5. Carregamento de imagens](#5-carregamento-de-imagens)
- [6. Temas](#6-temas)
- [7. Exportar, imprimir e partilhar](#7-exportar-imprimir-e-partilhar)
- [8. Pastas remotas (WebDAV / S3)](#8-pastas-remotas-webdav--s3)
- [9. Perguntas frequentes](#9-perguntas-frequentes)

---

## 1. Início rápido

**Abrir um ficheiro**: Ficheiro → Abrir (Ctrl+O), ou arraste um ficheiro `.md` para a janela. Cada documento tem o seu próprio separador; mude de separador com Ctrl+Tab / Ctrl+Shift+Tab e feche um com Ctrl+W. A roda do rato sobre a barra de separadores também muda de separador: depois do último, volta ao primeiro; com **Definições → Geral → A roda do rato dá a volta aos separadores** desativado, para em cada uma das pontas.

**Abrir uma pasta**: Ficheiro → Abrir pasta. A barra lateral à esquerda (Ctrl+Shift+L mostra-a ou esconde-a; **Definições → Aparência → Barra lateral à direita** passa-a para a direita) tem duas páginas:

- **Ficheiros**: os documentos da pasta. Um clique simples pré-visualiza um ficheiro (o separador é substituído quando abre outro ficheiro); um duplo clique abre-o de facto. A lupa no topo da barra lateral pesquisa a pasta inteira (Ctrl+Shift+F): primeiro são listados os nomes de ficheiros e pastas, em Nomes de ficheiro, e depois, à medida que são encontrados, os ficheiros cujo texto contém as palavras, em Conteúdo. Um ficheiro cujo nome e texto correspondam aparece uma só vez, em Nomes de ficheiro, com a indicação «O conteúdo também corresponde». Nomes de ficheiro mostra cinco até escolher Mostrar todos; o título de um grupo recolhe-o. Clicar numa pasta mostra-a na árvore de Ficheiros; clicar num ficheiro abre-o e, se o texto correspondeu, encontra as palavras nele. A pesquisa procura primeiro na pasta do documento que está à frente e depois na pasta que a árvore de Ficheiros mostra; quando o documento não está nessa pasta, os ficheiros ao lado dele aparecem com o nome da respetiva pasta à frente Os dois botões à direita do nome da pasta, no topo do painel lateral, criam um **Novo arquivo** ou uma **Nova pasta** nessa pasta; o espaço livre abaixo da última linha da árvore oferece o mesmo com o botão direito.
- **Estrutura**: os títulos do documento atual; clique num para saltar para ele. Enquanto escreve (também no modo de código-fonte), o título em que se encontra fica realçado

**Guardar**: Ctrl+S; Guardar como é Ctrl+Shift+S. Da primeira vez que um documento novo é guardado, o nome de ficheiro proposto é o seu primeiro título de nível 1 (`# Título`). As alterações não guardadas são copiadas regularmente e, se a aplicação fechar inesperadamente, são repostas da próxima vez que a abrir. No arranque seguinte, os separadores que tinha abertos da última vez voltam automaticamente. Fechar um documento com alterações não guardadas pergunta se as quer guardar; com **Definições → Geral → Manter alterações não guardadas ao fechar** ativado, não pergunta, e os documentos não guardados voltam tal como estavam, ainda marcados como não guardados.

**Um ficheiro alterado por outro programa**: é recarregado (**Recarregar automaticamente em alterações externas**), depois de perguntar primeiro (**Perguntar antes de recarregar**). Com esta desativada, um documento sem alterações suas por guardar é carregado logo do disco, sem nenhuma janela; com alterações por guardar, continua a perguntar primeiro, para que não perca nada do seu texto. Para carregar mesmo assim a versão do disco, sem pergunta, ative **Recarregar um ficheiro alterado no disco mesmo com alterações por guardar** (desativada por predefinição): as suas alterações ficam guardadas numa cópia que Ctrl+Z repõe. Quando a pergunta aparece e tem alterações suas, nenhuma das versões se perde: **Manter a minha** é a predefinição (Enter), e a versão do disco é guardada numa cópia; com **Recarregar**, a sua é guardada numa cópia e Ctrl+Z repõe-na. As cópias ficam na pasta Backup\Kept dos dados da aplicação; a pergunta mostra o caminho completo. Uma gravação que encontre o ficheiro alterado por outro programa sem que isso tenha sido notado (por exemplo, com **Recarregar automaticamente em alterações externas** desativada nesse momento) também pergunta primeiro em vez de o substituir, e a gravação automática não escreve nada enquanto a pergunta estiver aberta. Um documento que volte a abrir regressa ao sítio onde estava a editar (**Lembrar a posição do cursor**). As três estão em **Definições → Geral**.

**Codificações de ficheiro**: um ficheiro sem BOM é lido na codificação que o seu conteúdo indicar: UTF-8, GBK / GB18030, Big5, Shift-JIS, EUC-KR, Windows-1251 / 1252 ou UTF-16 sem marca. Um ficheiro que não possa ser lido de volta exatamente nunca é substituído pela gravação automática, e uma gravação manual pergunta primeiro se o quer guardar como UTF-8; o item da codificação na barra de estado reabre-o noutra codificação.

**Definições**: Ctrl+, ou a roda dentada no canto superior direito da janela.

**Aplicação predefinida**: o instalador permite escolher se os ficheiros `.md` abrem com esta aplicação por predefinição; seja como for, ela aparece em «Abrir com» e nas Aplicações predefinidas do Windows. Desinstalar remove-a desses sítios.

O menu **Ajuda**: **Guia do utilizador** (este guia), **Atalhos** (a página de atalhos das definições), feedback (ver a secção 9) e **Sobre**.

**Página inicial**: um separador vazio mostra a página inicial: um novo documento, abrir um ficheiro ou uma pasta, os seus favoritos e os ficheiros e pastas que abriu recentemente. Basta começar a escrever para escrever no documento vazio. Ficheiro → Início (Ctrl+Shift+H) ou o ⌂ à esquerda da barra de separadores trazem-na de volta sem fechar nada. Pode ser desativada em Definições → Geral → Arranque.

**Ficheiros recentes e favoritos**: Ficheiro → Abrir recente lista ficheiros e, no submenu Pastas, pastas. Cada entrada mostra o nome e a pasta onde está; passe o rato por cima para ver o caminho completo. Um ficheiro ou pasta que já não exista aparece a cinzento. Clique com o botão direito numa entrada (ou prima Delete) para a remover; **Limpar ficheiros recentes**, e **Limpar pastas recentes** no submenu Pastas, esvaziam as duas listas, uma de cada vez. Em **Definições → Geral** pode desativar **Memorizar ficheiros abertos recentemente** ou esvaziar ambas as listas de uma vez com **Limpar ficheiros e pastas recentes**. Clique com o botão direito num ficheiro ou numa pasta da barra lateral, ou num separador, para o adicionar aos favoritos, que aparecem por cima da árvore de ficheiros; para a pasta que a árvore mostra, clique com o botão direito no espaço livre da árvore ou no nome da pasta no topo da barra lateral → **Adicionar aos favoritos**. Um ficheiro ou pasta eliminado na árvore (botão direito → **Eliminar**) vai para a Reciclagem e sai da árvore, mesmo que seja um documento aberto. O nome da pasta no topo da barra lateral abre um menu para subir um nível, ir para uma pasta acima ou para uma pasta favorita ou recente.

**Outras definições que convém conhecer**:

- **Definições → Aparência → Modo compacto**: a barra de menus e o título na mesma linha
- **Definições → Aparência → Animações de janela** (desativada por predefinição): desativada, as páginas, a barra lateral e os menus aparecem de imediato, e as definições abrem e fecham mais depressa; ativada, as páginas deslizam e os menus desvanecem
- **Definições → Geral → Permitir automatização local** (desativada por predefinição): os programas que executa neste computador podem ler e editar os documentos abertos; o título da janela indica quando há um ligado. **Realçar alterações feitas por programas** realça brevemente o texto que um desses programas alterou
- **Definições → Geral → Libertar memória ao minimizar** (desativada por predefinição): o editor de uma janela minimizada devolve a memória que puder (cerca de 1 GB com um documento longo); a janela pode demorar um pouco mais a voltar
- **Definições → Geral → Editor de Markdown predefinido**: **Abrir Aplicações predefinidas** abre Aplicações predefinidas nas Definições do Windows, onde escolhe esta aplicação para os ficheiros `.md` (o Windows não deixa uma aplicação tornar-se predefinida sozinha: escolhe-a lá uma vez)

---

## 2. Quatro modos

| Modo | Como ativar | Para que serve |
|---|---|---|
| Edição visual | Predefinido | WYSIWYG: escreve diretamente na página formatada |
| Modo de código-fonte | Ver → Modo de código-fonte, Ctrl+/ | Editar o Markdown em bruto |
| Modo de leitura | Ver → Modo de leitura, Ctrl+Shift+R | Só de leitura, para que nada mude por engano; continua a poder selecionar e copiar |
| Modo de foco / Modo de máquina de escrever | F8 / F9 | O Modo de foco esbate os outros parágrafos; o Modo de máquina de escrever mantém a linha atual no meio do ecrã |

Nos ficheiros de texto simples (`.txt`, `.text`, `.log`, e ficheiros de configuração e de dados: `.ini`, `.cfg`, `.conf`, `.json`, `.toml`, `.yaml`, `.yml`, `.xml`, `.csv`, `.tsv`) o Markdown não é interpretado: na edição visual são apresentados como prosa (sem números de linha), no modo de código-fonte como código (com números de linha), sem `#` nem `*` realçados em nenhum dos dois, e alterna entre ambos como habitualmente; são guardados exatamente como estavam, à exceção do que alterar. Uma parte delimitada com ` ```md ` ou ` ```markdown ` é desenhada como Markdown na edição visual, e as suas linhas voltam a ser mostradas quando o cursor entra nela; para ter um bloco de código lá dentro, delimite a parte com uma vedação mais longa (` ````md `) ou com tils (`~~~md`).

**O aviso na primeira edição visual**: algumas formas de escrever são reescritas quando editadas no editor visual (HTML em bruto, algumas formas de listas ou tabelas). Da primeira vez que edita visualmente um documento destes, um cartão no canto inferior direito diz o que pode ser reescrito; para o manter como está, edite no modo de código-fonte. **Não mostrar novamente para este documento** no cartão desativa-o para esse documento; desativar **Avisar quando a primeira edição no modo visual puder reescrever conteúdo** nas definições desativa-o para todos.

**Editar vários sítios ao mesmo tempo (modo de código-fonte)**: Ctrl+clique acrescenta um cursor onde clica; Alt+arrastar para cima ou para baixo põe um cursor em cada linha percorrida; Ctrl+D seleciona a palavra do cursor e cada toque seguinte acrescenta a ocorrência seguinte. O que escrever ou apagar depois acontece em todos; um só Ctrl+Z desfaz tudo e Esc volta a um só cursor. Ctrl+D também funciona na edição visual: seleciona a palavra do cursor, cada toque seguinte acrescenta a ocorrência seguinte (também em negrito, listas e tabelas), e Ctrl+Shift+D larga a última acrescentada e toma a seguinte; o que escrever depois substitui cada uma delas mantendo a formatação (uma palavra em negrito continua em negrito), um só Ctrl+Z desfaz, e Esc, um clique ou mover o cursor termina. Na edição visual todos os sítios recebem o mesmo texto: não são cursores para editar em separado. Com «Apenas na seleção» ligado na barra de pesquisa, Ctrl+D só procura dentro desse intervalo. No modo de código-fonte, Ctrl+Shift+D também salta. Alt+↑/↓ move a linha do cursor (ou as linhas selecionadas) uma posição para cima ou para baixo, e Shift+Alt+↑/↓ copia-as acima ou abaixo. Na edição visual, Alt+↑/↓ move o bloco do cursor (um parágrafo, título, tabela, bloco de código, etc.; numa lista, o item com os seus subitens, dentro da sua lista) para lá do bloco acima ou abaixo, e Shift+Alt+↑/↓ copia-o acima ou abaixo.

F11 ativa e desativa o ecrã inteiro.

Em **Definições → Editor**, algumas definições alteram o que vê:

- **Tipo de letra**: **Escolher…** ao lado lista todos os tipos de letra instalados no computador, cada um mostrado com o seu próprio aspeto, com uma caixa por cima para os pesquisar; o tipo de letra que escolher fica em primeiro lugar, e os tipos de letra alternativos escritos a seguir (um tipo de letra chinês, por exemplo) mantêm-se
- **Mostrar sempre as marcas de Markdown**: as marcas de Markdown (`**`, `#`, o endereço de uma ligação) aparecem em todos os parágrafos, e não apenas onde está o cursor
- **Mostrar linhas em branco adicionais**: as linhas vazias entre parágrafos também ocupam espaço no Modo de leitura e nas exportações para HTML e PDF, tal como durante a edição; o próprio ficheiro não é alterado
- **Unir as linhas de um parágrafo**: como uma quebra de linha simples dentro de um parágrafo (feita com Shift+Enter, por exemplo) aparece no Modo de leitura e em todas as exportações (HTML, PDF, imagem, Copiar como HTML). Desativada (a predefinição), continua a ser uma quebra de linha, tal como a vê ao editar; ativada, aparece como um espaço, como o Markdown especifica, sem espaço entre caracteres chineses ou japoneses. Em qualquer dos casos, para manter uma quebra, termine a linha com dois espaços ou uma barra invertida. Durante a edição, as linhas aparecem sempre como estão no ficheiro, e o ficheiro não é alterado
- **\( \) e \[ \] como delimitadores de fórmulas**: além de `$…$` e `$$…$$`, os delimitadores do LaTeX `\(…\)` (em linha) e `\[…\]` (um bloco: `\[` e `\]` em linhas próprias, ou uma linha inteira `\[ … \]`) também aparecem como fórmulas e são exportados como fórmulas; ao guardar, os delimitadores ficam como foram escritos. Desativada por predefinição: nesse caso, `\(` e `\[` são parênteses escapados, como no Markdown. Uma fórmula sem quaisquer delimitadores (copiada de um OCR, por exemplo) não se distingue de texto: acrescente `$$` ou `\[ \]` à volta dela
- **Sobrescrito e subscrito** (desativado por predefinição): ativado, `^texto^` aparece como sobrescrito e `~texto~` como subscrito (sem espaços dentro: `x^2^`, `H~2~O`), também nas exportações e cópias; `~~texto~~` continua riscado e o ficheiro não muda. Desativado por predefinição porque um `~` ou `^` isolado é comum em texto normal (`1~6`)
- **Novo da área de transferência** (menu Ficheiro, Alt+Shift+N): um novo separador com o texto da área de transferência colado, apresentado - colado como Ctrl+V cola (a formatação de uma página Web como Markdown); se não houver texto na área de transferência, avisa e não cria nenhum separador. Definições > Geral > «Novo da área de transferência» também em outros programas (desativada por predefinição): a tecla passa a funcionar em qualquer programa, e a janela vem para a frente; a tecla altera-se em Atalhos, e é indicado se outro programa já a estiver a usar. A aplicação tem de estar em execução (sem nenhuma janela aberta, ative Continuar em execução)
- **Verificar atualizações** (Definições > Sobre): se já saiu uma versão mais recente, com a respetiva página de transferência; nada é transferido nem instalado. «Verificar atualizações automaticamente (uma vez por dia)» está desativada por predefinição; ativada, um arranque verifica uma vez por dia e uma versão mais recente é indicada no canto inferior direito da janela. Só existe em compilações com um canal de versões; uma instalada a partir da Microsoft Store é atualizada pela Store e não mostra nada disto
- **Números de linha nos blocos de código**: números ao lado das linhas de um bloco de código. Com eles ativados, uma linha longa num bloco de código deixa de quebrar e desloca-se na horizontal. Os números não são escritos no ficheiro, nem copiados, nem impressos
- **Deslocar para além do fim**: a página continua a deslocar-se até a última linha ficar no meio da janela, para que não fique colada ao fundo enquanto escreve (o modo de máquina de escrever já faz isto)
- **Selecionar tudo por etapas**: Ctrl+A seleciona primeiro o parágrafo onde está o cursor, depois a lista, a citação ou outro bloco à volta, um nível de cada vez, e por fim o documento inteiro (no modo de código-fonte: o parágrafo, depois o documento). Ativada por predefinição; desativada, Ctrl+A seleciona tudo de uma vez
- **Teclas do Vim**: Vim no Modo de código-fonte (`:w` guarda, `:q` fecha o separador); j/k, gg/G, ]] e / para se deslocar no Modo de leitura. Não funciona na edição visual

No Modo de leitura, o menu do botão direito só tem as opções de copiar e Selecionar tudo:

- **Copiar**: mantém a formatação quando cola no Word ou num e-mail
- **Copiar como texto sem formatação**: retira a marcação Markdown e copia o texto tal como aparece na página

Durante a edição, o menu do botão direito tem também **Copiar como Markdown** (Ctrl+Shift+C), que copia o Markdown em bruto. A partir do teclado, a tecla de menu ou Shift+F10 abre o menu do botão direito no cursor.

**Copiar diagramas, fórmulas e tabelas**: passe o rato sobre um diagrama, um bloco matemático ou uma tabela e aparece um botão de copiar no canto superior direito. Um diagrama é copiado como imagem: uma imagem no Word, e de novo o seu Markdown quando colado aqui. Uma fórmula colada no Word é uma equação que pode continuar a editar; uma tabela colada no Word ou noutro editor de texto formatado é uma tabela. Clique com o botão direito numa tabela para ter também **Copiar tabela** (não no Modo de código-fonte).

**Copiar uma tabela como texto**: clique com o botão direito numa tabela e escolha **Copiar tabela como** > **Texto sem formatação**, **CSV** ou **TSV**, no editor visual, no modo de leitura e no modo de código-fonte. O texto sem formatação alinha as colunas com espaços e põe uma linha sob o cabeçalho, para e-mails, conversas e comentários de código; CSV e TSV são para folhas de cálculo e programas (uma folha de cálculo cola TSV como células). Ligações, código e negrito nas células dão o seu texto, `\|` passa a `|`, e um `<br>` é uma quebra de linha no texto sem formatação e no CSV e um espaço no TSV. Selecione primeiro algumas células (arrastando por cima delas, ou selecionando de uma célula para outra) e o menu passa a **Copiar células selecionadas como**, que copia só essas.

**A barra de estado** (no fundo da janela; Ver → Barra de estado mostra-a e esconde-a):

- **Botão de modo**: o ícone mostra o modo atual (visual, código-fonte, leitura); um clique lista os modos. O olho ao lado entra no Modo de leitura com um clique, e a etiqueta «Modo de leitura» leva-o de volta ao modo de onde veio (o Modo de código-fonte, se era onde estava)
- **Título atual**: o título sob o qual está o cursor; um clique abre a estrutura
- **Codificação e finais de linha**: por exemplo «UTF-8 · LF». Um clique permite mudar os finais de linha (LF / CRLF), converter o ficheiro para UTF-8 ou reabrir um ficheiro sem BOM noutra codificação, como GB18030 ou Big5 (não enquanto houver alterações por guardar). Oculto por predefinição: clique com o botão direito na barra de estado para o mostrar
- **Estado da gravação**: Guardado / Não guardado / Gravação automática em pausa. Passe o rato por cima para ver porque é que a gravação automática foi posta em pausa (por exemplo, um ficheiro que não pôde ser lido sem perdas); um clique guarda
- **Contagem de palavras**: contada sobre o texto que vê na página (sem marcação Markdown nem endereços de ligações; cada carácter han ou kana conta como uma palavra); com uma seleção, mostra a parte selecionada. Um clique mostra os pormenores: caracteres com e sem espaços, caracteres CJK, parágrafos, títulos, imagens, ligações e um tempo de leitura estimado, e permite escolher se a barra de estado mostra caracteres ou palavras
- **Notificações** (o sino): as notificações que apareceram no canto inferior direito durante esta execução - uma exportação concluída, uma cópia não feita, a reescrita da primeira edição, uma versão mais recente - as mais recentes primeiro, com os respetivos botões (Abrir localização do ficheiro, por exemplo); um ponto no sino enquanto houver alguma por ler. Uma notificação que desativou («Não mostrar novamente para este documento») deixa de aparecer, mas continua listada aqui. Ficam guardadas até a aplicação ser fechada.

Clique com o botão direito na barra de estado para escolher os itens que mostra; numa janela demasiado estreita para todos, os que não cabem vão para o menu «...» à direita.

---

## 3. Formatação e atalhos

Na edição visual, escrever sintaxe Markdown transforma-a de imediato em formatação: `## ` no início de uma linha cria um título de nível 2, `- ` inicia uma lista, `> ` uma citação, três acentos graves um bloco de código e `$$` um bloco matemático.

**Arrastar itens de lista**: com o ponteiro sobre um item de lista, aparece uma pega (⋮⋮) à esquerda; segure a pega e arraste o item para cima ou para baixo na sua lista, juntamente com os itens nele aninhados; durante o arrasto, mova para a direita para o pôr sob o item de cima, para a esquerda para o tirar um nível. Também pode ir para outra lista do documento (passando por parágrafos e títulos, ou para uma lista dentro de uma citação), onde adota o marcador ou a numeração dessa lista; largado fora das listas, entre dois parágrafos, torna-se uma lista própria, com um só item. Largado mesmo ao lado de uma lista com o mesmo marcador, junta-se a essa lista (depois de guardadas, as duas seriam lidas de qualquer modo como uma só). Perto do limite superior ou inferior da janela, a página desloca-se, tanto mais depressa quanto mais perto estiver do limite. Uma linha mostra onde vai ficar e a que nível (fora das listas, a linha começa na margem esquerda do texto); Esc cancela o arrasto, e um só Ctrl+Z desfaz uma deslocação, deixando ambas as listas como estavam.

**Tabelas**: selecione várias células arrastando e depois Ctrl+C / Ctrl+X copia-as ou corta-as; colar sobre células selecionadas (linhas e colunas copiadas do Excel, por exemplo) preenche-as célula a célula. Ctrl+A numa célula seleciona primeiro o texto dessa célula.

**Negrito, itálico e as outras formatações** (o menu do botão direito, o menu **Formato** e os atalhos funcionam da mesma forma):

- Numa palavra com várias formatações (`***negrito itálico***`, `<u>**negrito**</u>`), cada uma aparece premida, e a que premir é retirada, interior ou exterior, deixando as outras. O mesmo acontece quando as marcas ocultas também estão selecionadas (com Ctrl+A, por exemplo).
- Sem nada selecionado, apenas com o cursor, Negrito (e também Itálico, Sublinhado, Rasurado, Código em linha e semelhantes) não insere nada no documento: o botão aparece premido e o que escrever a seguir fica com essa formatação, como no Word; premido de novo, ou com o cursor deslocado, é abandonado. Um só Ctrl+Z retira o texto escrito juntamente com a formatação.
- Enter (ou Shift+Enter) no fim de uma formatação HTML como `<u>…</u>`, `<sub>` ou `<sup>` mantém a etiqueta de fecho com o texto na sua linha; a nova linha fica sem formatação.

| Ação | Atalho |
|---|---|
| Título 1–6 / Parágrafo | Ctrl+1 … Ctrl+6 / Ctrl+0 |
| Aumentar / diminuir o nível do título | Ctrl+= / Ctrl+- |
| Negrito / itálico / sublinhado | Ctrl+B / Ctrl+I / Ctrl+U |
| Rasurado | Alt+Shift+5 |
| Código em linha | Ctrl+Shift+` |
| Ligação / imagem | Ctrl+K / Ctrl+Shift+I |
| Limpar formatação | Ctrl+\ |
| Lista numerada / marcadores / lista de tarefas | Ctrl+Shift+[ / Ctrl+Shift+] / Ctrl+Shift+X |
| Citação / bloco de código / bloco matemático / tabela | Ctrl+Shift+Q / Ctrl+Shift+K / Ctrl+Shift+M / Ctrl+Shift+T |
| Inserir parágrafo antes / depois | Ctrl+Shift+Enter / Ctrl+Enter |
| Tabela: adicionar uma linha abaixo / quebra de linha numa célula / sair da tabela | Enter / Shift+Enter ou Alt+Enter / Ctrl+Enter |
| Localizar / substituir / localizar seguinte | Ctrl+F / Ctrl+H / F3 |
| Substituir a correspondência atual / substituir tudo | Ctrl+Shift+1 / Ctrl+Alt+Enter |
| Alternar marca / marca seguinte / marca anterior | Ctrl+F2 / F2 / Shift+F2 |
| Colar como texto simples | Ctrl+Shift+V |
| Ampliar / reduzir / repor o zoom | Ctrl+Shift+= / Ctrl+Shift+- / Ctrl+Shift+0 (Ctrl+roda também faz zoom) |
| Último separador utilizado / separador 1–9 | Alt+0 / Alt+1 … Alt+9 |
| Imprimir | Alt+Shift+P |

Pode alterar todos os atalhos em **Definições → Geral → Atalhos**. Para mudar para um separador pela sua posição, escolhe apenas as teclas modificadoras; os algarismos são sempre 1–9.

O último grupo da página de atalhos é **Teclas de edição (não recomendado alterar)**: avançar / célula seguinte da tabela (Tab), recuar / célula anterior da tabela (Shift+Tab), quebra de linha dentro de um parágrafo (Shift+Enter), quebra de linha numa célula de tabela (Alt+Enter), ir para o início / fim do documento (Ctrl+Home / Ctrl+End), fechar a barra de pesquisa, uma caixa de diálogo ou um painel (Esc), pré-visualizar a imagem selecionada (Space), abrir uma ligação (Ctrl+clique durante a edição; escolhe apenas as teclas modificadoras mantidas premidas ao clicar, e no modo de leitura um clique simples abre-a) e sair de uma tabela (Ctrl+Enter; por predefinição, a mesma tecla que **Inserir parágrafo depois**, e alterar uma deixa a outra como estava). Também pode alterar estas, até para uma única tecla sem modificadores; o seletor avisa então «Esta tecla é muito usada ao editar. Alterá-la pode entrar em conflito com os seus hábitos ou com outros programas.» e permite confirmar na mesma; **Repor predefinição** no seletor repõe a tecla (todos os atalhos têm esta opção). Depois de anular, refazer, selecionar tudo e semelhantes receberem outras teclas, os antigos Ctrl+Z, Ctrl+Y e Ctrl+A deixam de fazer o que quer que seja.

**Pesquisar no documento**: a barra de pesquisa mostra em que correspondência está e quantas existem. O botão «Mostrar todos os resultados» abre a página Pesquisar no documento da barra lateral: o número de correspondências e o texto à volta de cada uma (até 500; se houver mais, pede-lhe que continue a escrever). Clique numa, ou escolha-a com as teclas de seta e prima Enter, para ir até ela com a correspondência selecionada. O botão de fechar da página leva a barra lateral de volta à página em que estava (ou fecha-a de novo, se estava fechada); fechar a barra de pesquisa também fecha a página.

**Apenas na seleção**: com o botão «Apenas na seleção» ligado na barra de pesquisa, a contagem, anterior/seguinte, Substituir e Substituir tudo só atuam no texto que estava selecionado quando foi ligado (mostrado com um fundo ténue; pode abranger vários parágrafos, itens de lista e células de tabela), e o intervalo cresce ou encolhe com o texto substituído. Selecione várias linhas ou um trecho mais longo e prima Ctrl+F ou Ctrl+H, e liga-se sozinho (a palavra da caixa de pesquisa mantém-se); sem nada selecionado não liga, e desliga-se ao fechar a barra de pesquisa. Substituir tudo é uma só alteração nos dois modos: um Ctrl+Z desfá-la.

**Marcas**: os sítios a que volta num documento longo podem ser marcados, e há teclas que o levam de um para o seguinte. Com o cursor num parágrafo (também num título, num item de lista ou num bloco de código), prima **Ctrl+F2**: aparece uma pequena fita de marcador na margem ao lado do bloco; prima de novo para retirar a marca. **F2** vai para a marca seguinte e **Shift+F2** para a anterior, voltando da última à primeira; o cursor vai para esse bloco e a página desloca-se até lá. Os comandos estão em **Editar → Marcas**, com **Limpar as marcas deste documento**. No modo de código-fonte, as marcas aparecem nos números de linha, e no modo de leitura F2 e Shift+F2 também saltam.

- As marcas não são escritas no ficheiro: o Markdown não muda em nada. São guardadas nos dados da aplicação neste computador, pelo caminho do ficheiro, por isso continuam lá quando volta a abrir o documento. Mudar-lhe o nome ou movê-lo na barra lateral, ou **Guardar como**, leva-as consigo.
- Enquanto edita, uma marca acompanha o seu bloco (parágrafos acrescentados ou removidos acima dele, o seu próprio texto alterado). Se o ficheiro tiver sido alterado noutro lado, as suas marcas são reencontradas pelo texto quando é aberto, e uma marca cujo texto já não exista é descartada.
- Um documento novo que nunca foi guardado também pode ter marcas, que se mantêm quando o guarda; mas mudar para outro separador e voltar antes de o guardar faz com que se percam.

O menu **Parágrafo** também permite inserir gráficos (Fluxograma, Diagrama de sequência, Mermaid, Diagrama PlantUML, Gráfico Vega), notas de rodapé, uma linha horizontal, metadados YAML e muito mais.

**Blocos recolhíveis (`<details>`)**: escrito tal como o GitHub o escreve - `<details>`, uma linha `<summary>Título</summary>`, uma linha em branco, o Markdown lá dentro, uma linha em branco, `</details>` - aparece como um bloco que abre e fecha, com as listas, citações, código, tabelas e imagens nele contidos mostrados e editados como em qualquer outro sítio.

- **Abrir e fechar**: clique no título ou no triângulo à esquerda dele. Isso altera a forma como é mostrado, não o ficheiro; um bloco escrito `<details open>` é mostrado aberto.
- **Mudar-lhe o nome**: faça duplo clique no título. Enter no título não cria uma quebra de linha: abre o bloco e coloca o cursor dentro dele.
- **Criar um**: **Parágrafo > Bloco recolhível** coloca o parágrafo onde está o cursor (ou os selecionados) num novo bloco, com o cursor no título vazio para lhe dar um nome; ou escreva `<details>` numa linha vazia e prima Enter. **Parágrafo > Bloco recolhível** de novo dentro de um bloco, ou Backspace no início do título, desfá-lo, deixando no lugar o que estava lá dentro.
- **O resto**: as teclas de seta param apenas no título de um bloco fechado; uma pesquisa, a estrutura ou uma anulação que caia num bloco fechado abre-o; a estrutura também lista os títulos dentro dos blocos. Um bloco copiado, ou copiado de uma página Web (do GitHub), volta a ser um bloco quando colado. Exportado para HTML, cada um fica como o ficheiro o tem; para PDF, como imagem e impresso, ficam todos abertos; para Word (Pro), o título é um parágrafo a negrito seguido do conteúdo do bloco.
- É guardado tal como foi escrito: aberto e guardado de novo, o ficheiro fica igual. Só essa forma é reconhecida; um `<details>` com outros atributos (uma `class`, por exemplo) ou sem uma linha `</details>` própria é mostrado como um bloco HTML, como antes. Para os ter como antes, desative **Definições > Editor > Blocos `<details>` recolhíveis**.

Os diagramas PlantUML só são desenhados se ativar **Definições → Editor → Desenhar diagramas PlantUML**, que envia o código do diagrama para plantuml.com para ser desenhado. Indique o endereço de um servidor seu em **Servidor PlantUML**, logo abaixo, e o código dos diagramas não sai das suas mãos.

Os diagramas Mermaid são desenhados pelo Pele: muito mais depressa (cerca de um milissegundo cada), com mais tipos de diagrama (agentflow e usecase, por exemplo) e coloridos pelo tema. Escolha **Mermaid** em **Definições → Editor → Desenhar diagramas Mermaid com** para que seja o Mermaid a desenhá-los, com o esquema que o próprio Mermaid lhes dá. As exportações e o botão de copiar usam o que estiver escolhido.

---

## 4. Imagens

### 4.1 Formas de inserir uma imagem

| Método | Como |
|---|---|
| Colar uma captura de ecrã | Uma imagem na área de transferência (de uma ferramenta de captura de ecrã, do «Copiar imagem» de um navegador, etc.): prima Ctrl+V |
| Colar um ficheiro de imagem | Copie o ficheiro de imagem no Explorador de Ficheiros e prima Ctrl+V |
| Arrastá-la para dentro | Arraste ficheiros de imagem para a janela; arraste vários de uma vez e cada um fica com o seu próprio parágrafo, por ordem, e uma só anulação retira-os a todos |
| Menu | Formato → Imagem (Ctrl+Shift+I); na caixa de diálogo «Editar imagem», escreva um caminho ou clique em «Procurar...» (pode escolher vários ficheiros) |
| À mão | Escreva `![说明文字](路径)` |

Formatos de imagem suportados: `.png .jpg .jpeg .gif .svg .webp .jfif`.

### 4.2 O que acontece a uma imagem quando a insere

Abra **Definições → Imagem → Ação ao inserir imagem**. As imagens dividem-se em três tipos, e escolhe uma ação separada para cada um:

- **Imagem da área de transferência**: capturas de ecrã e semelhantes; não os ficheiros de imagem copiados nem as imagens da Web
- **Imagem local**: ficheiros de imagem no seu computador (colados, arrastados ou escolhidos numa caixa de diálogo)
- **Imagem da Web**: endereços de imagens que começam por `http(s)://`

| Ação | Imagem da área de transferência | Imagem local | Imagem da Web |
|---|---|---|---|
| **Nenhuma ação** (predefinição) | Guardada como PNG na «Pasta raiz predefinida das imagens»; o documento recebe um caminho absoluto (`file:///...`) | O documento aponta para o ficheiro original | O documento aponta para o endereço Web |
| **Copiar para o caminho** | Guardada como PNG na pasta que escolher | Uma cópia vai para a pasta que escolher | Transferida para a pasta que escolher |
| **Carregar imagem** | Carregada para o seu serviço de alojamento de imagens; o documento recebe o endereço Web | Carregada; o documento recebe o endereço Web | Transferida e depois carregada; o documento recebe o endereço Web |

Quando escolhe «Copiar para o caminho», aparece por baixo uma caixa para a pasta; a predefinição é `./images`. Um caminho relativo é relativo **à pasta onde está o documento**. Pode usar estas variáveis:

| Variável | Significado | Exemplo (documento `D:\笔记\周报.md`, data 2026-10-07) |
|---|---|---|
| `${filename}` | Nome do ficheiro do documento sem a extensão | `周报` |
| `${filedir}` | Pasta onde está o documento | `D:\笔记` |
| `${year}` `${month}` `${day}` | Ano, mês e dia de hoje | `2026` `10` `07` |

**Exemplos:**

| Definição da pasta | As imagens vão para | Escrito no documento como |
|---|---|---|
| `./images` | `D:\笔记\images\` | `![](./images/截图.png)` |
| `./${filename}.assets` | `D:\笔记\周报.assets\` | `![](./周报.assets/截图.png)` |
| `./images/${year}-${month}` | `D:\笔记\images\2026-10\` | `![](./images/2026-10/截图.png)` |
| `D:\图库\${year}` | `D:\图库\2026\` | Caminho absoluto |

`./${filename}.assets` segue a convenção do Typora: uma pasta de imagens por documento. Quando mover o documento, mova a pasta com ele.

**Outras definições relacionadas** (na mesma página):

- **Pasta raiz predefinida das imagens**: usada como base dos caminhos relativos enquanto o documento ainda não tiver sido guardado; as imagens da área de transferência também vão para aqui quando a sua ação é «Nenhuma ação». A predefinição é `Imagens\Typedown`.
- **Dar prioridade a caminhos relativos**: quando a ação para as imagens locais é «Nenhuma ação», os caminhos absolutos são reescritos em relação ao documento. Útil quando as imagens e os documentos estão na mesma pasta, que move como um todo ou mantém no Git.
- **Adicionar "./" antes de um caminho relativo**: coloca `./` à frente dos caminhos relativos da definição anterior.

> Os espaços num caminho são escritos como `%20`; os caracteres não ASCII, como o chinês, ficam como estão, por exemplo `![](./images/我的%20截图.png)`.

### 4.3 Configurações recomendadas

**Notas guardadas localmente ou numa pasta sincronizada (OneDrive, Nutstore, etc.)**: as imagens acompanham o documento.

- Imagem da área de transferência: Copiar para o caminho, `./${filename}.assets`
- Imagem local: Copiar para o caminho, `./${filename}.assets`
- Imagem da Web: Nenhuma ação

**Blogues ou publicação online**: coloque todas as imagens num serviço de alojamento de imagens (ver a secção 5).

- Escolha «Carregar imagem» para os três tipos
- Ou escreva como na configuração acima e, antes de publicar, use **Ficheiro → Carregar imagens locais** para carregar tudo de uma vez

### 4.4 O menu do botão direito de uma imagem

Clique com o botão direito numa imagem → **Imagem**:

| Item de menu | O que faz |
|---|---|
| Guardar imagem como... | Guarda uma cópia; o documento fica como está |
| Copiar e atualizar a referência... | Copia-a para um local à sua escolha, **e o documento passa a apontar para o novo local** |
| Mover e atualizar a referência... | O mesmo que acima, e elimina o ficheiro original (só imagens locais) |
| Carregar imagem | Escolha uma configuração de carregamento; carrega esta imagem e substitui o seu endereço pelo endereço Web |
| Abrir localização da imagem | Abre a pasta da imagem no Explorador de Ficheiros (só imagens locais) |
| Eliminar ficheiro de imagem... | Elimina o ficheiro de imagem e retira a imagem do documento (só imagens locais) |

No modo de leitura, só estão disponíveis **Guardar imagem como** e **Abrir localização da imagem**; os itens que alteram o documento ou os ficheiros não.

Clicar numa imagem mostra uma barra de ferramentas flutuante: Editar, Inline / Alinhar à esquerda / Centrar / Alinhar à direita, Zoom (25%–200%) e Eliminar. O alinhamento e o zoom escrevem a imagem como uma etiqueta `<img>`. Com uma imagem selecionada, também pode arrastar o pequeno quadrado no canto inferior direito para a redimensionar livremente (mantém as proporções e é escrita como o mesmo zoom).

---

## 5. Carregamento de imagens

### 5.1 Configurar em três passos

1. **Definições → Imagem → Configurações de carregamento de imagens → Adicionar**: dê-lhe um nome e escolha um método de carregamento
2. Preencha os parâmetros na página da configuração e depois clique em **Testar carregamento → Ficheiro do seletor** e escolha uma imagem para experimentar. Se correr bem, é mostrado o endereço carregado. (Quando o interruptor «Ativar» no topo da página da configuração está desligado, a configuração não aparece nos menus de carregamento)
3. De volta a **Definições → Imagem**, escolha esta configuração em **Carregar com**

A partir daí:

- As imagens cuja ação ao inserir é «Carregar imagem» são carregadas quando as insere
- **Ficheiro → Carregar imagens locais** carrega de uma vez todas as imagens locais do documento atual
- Botão direito numa imagem → Imagem → Carregar imagem carrega apenas essa

Há hoje três métodos de carregamento: **S3 / R2 / OSS / COS** (armazenamento de objetos compatível com S3), **WebDAV** (um NAS, Nextcloud, etc.) e **PowerShell** (um script seu, que pode comunicar com qualquer serviço de alojamento de imagens). O S3 e o WebDAV podem usar uma conta guardada em **Definições → Armazenamento na nuvem**: a mesma conta serve para o carregamento de imagens e para Enviar para o telemóvel, e a palavra-passe ou as chaves ficam guardadas cifradas neste PC e só a sua conta do Windows as consegue ler.

### 5.2 S3 / R2 / OSS / COS

Para armazenamento de objetos com uma API S3: Cloudflare R2, Amazon S3, Alibaba Cloud OSS, Tencent Cloud COS, MinIO, etc.

**Armazenamento na nuvem**, no topo da página da configuração, escolhe a conta que este carregamento usa:

- Uma ligação S3 guardada em **Definições → Armazenamento na nuvem**: o Endpoint, a Region, as chaves de acesso e a definição de endereços no estilo de caminho são os da ligação; a página só pede o **Bucket**, a **Pasta no bucket** e a **URL pública**
- «As definições próprias deste carregamento (abaixo)»: preencha todos os campos abaixo, como antes
- **Adicionar armazenamento na nuvem…** abre **Definições → Armazenamento na nuvem**; depois de adicionar um, clique em **Voltar ao carregamento de imagens** no topo dessa página, e a ligação que adicionou fica escolhida

Da primeira vez que arranca uma versão com Armazenamento na nuvem, cada configuração de carregamento S3 totalmente preenchida torna-se uma ligação guardada (com o nome da configuração e a chave secreta guardada neste PC, cifrada para a sua conta Windows) e passa a usá-la; os seus próprios campos são mantidos, por isso voltar a uma versão mais antiga continua a carregar. Quando a mesma conta já está guardada, é usada essa em vez de uma segunda. Uma configuração cujo Endpoint seja um endereço `http://` simples na Internet (não https, nem da rede local) não é convertida e mantém os seus próprios campos.

| Campo | Descrição |
|---|---|
| Endpoint | Endereço do serviço; `https://` é acrescentado se o omitir |
| Region | Região; vazio significa `us-east-1`; para o R2, introduza `auto` |
| Bucket | Nome do bucket |
| Access Key ID / Secret Access Key | Chaves de acesso. A chave secreta é guardada cifrada com a sua conta Windows, nunca em texto simples |
| Endereços no estilo de caminho | Ative para o MinIO e alguns fornecedores |
| Pasta no bucket | Por exemplo `images/${year}/${month}`; as mesmas variáveis que em 4.2; vazio coloca os ficheiros na raiz do bucket |
| URL pública | O domínio que as pessoas usam para ver as imagens, por exemplo `https://img.example.com`; vazio usa o endereço do Endpoint |

Os ficheiros carregados recebem o nome `原文件名-8位哈希.扩展名` (nome original, um hash de 8 caracteres, a extensão), por exemplo `截图-3fa2c91b.png`; uma captura de ecrã colada recebe o nome `image-哈希.png` (`image-` seguido do hash). A mesma imagem recebe sempre o mesmo nome, por isso nunca é carregada em várias cópias.

**Exemplo: Cloudflare R2**

| Campo | Valor |
|---|---|
| Endpoint | `https://<账户ID>.r2.cloudflarestorage.com` |
| Region | `auto` |
| Bucket | `blog-images` |
| Access Key ID / Secret | Crie-as em R2 → Manage R2 API Tokens, com a permissão «Object Read & Write» |
| Pasta no bucket | `images/${year}/${month}` |
| URL pública | O domínio personalizado associado ao bucket, ou `https://pub-xxxx.r2.dev` depois de ativar o acesso público |

Depois de inserir `截图.png`, o documento contém:
`![截图](https://img.example.com/images/2026/10/截图-3fa2c91b.png)`

**Exemplo: Tencent Cloud COS**

| Campo | Valor |
|---|---|
| Endpoint | `https://cos.ap-guangzhou.myqcloud.com` (use a região do bucket) |
| Region | `ap-guangzhou` |
| Bucket | O nome completo do bucket, por exemplo `blog-1250000000` |
| URL pública | O domínio CDN associado, ou `https://blog-1250000000.cos.ap-guangzhou.myqcloud.com` |

**Exemplo: MinIO (alojado por si)**

| Campo | Valor |
|---|---|
| Endpoint | `http://192.168.1.10:9000` |
| Region | Deixe vazio |
| Endereços no estilo de caminho | Ativado |
| URL pública | Deixe vazio, ou o domínio do seu proxy inverso |

> O bucket tem de permitir acesso público de leitura; caso contrário, as outras pessoas não verão as imagens do seu documento. Para o formato exato do Endpoint e da Region, siga a documentação de compatibilidade com S3 do seu fornecedor.

### 5.3 WebDAV

Coloca as imagens numa ligação WebDAV guardada em **Definições → Armazenamento na nuvem** (um Synology ou outro NAS, Nextcloud, Jianguoyun, etc.).

| Campo | Descrição |
|---|---|
| Armazenamento na nuvem | Uma ligação WebDAV guardada; se ainda não tiver nenhuma, clique em **Adicionar armazenamento na nuvem…**, adicione uma e depois clique em **Voltar ao carregamento de imagens** |
| Pasta para as imagens | A pasta sob o endereço da ligação, por exemplo `images/${year}/${month}`; as mesmas variáveis que em 4.2; as pastas em falta são criadas |
| URL pública | **Obrigatória.** Um endereço onde estes ficheiros possam ser lidos sem iniciar sessão, por exemplo `https://img.example.com/` |

**Porque é que a URL pública é obrigatória**: o WebDAV pede um nome de utilizador e uma palavra-passe para ler um ficheiro, mas o editor, os seus outros dispositivos e os seus leitores abrem as imagens sem a sua palavra-passe WebDAV, por isso uma imagem ligada ao endereço WebDAV não apareceria (e o Typedown nunca escreve a palavra-passe no documento). Introduza um endereço que sirva os mesmos ficheiros sem iniciar sessão, como um site do Web Station no NAS que aponte para a mesma pasta, ou um proxy inverso que permita leitura anónima (cada ficheiro tem de abrir em endereço + pasta + nome do ficheiro; uma ligação de partilha com um token, como as que o Nextcloud cria, não serve). A ligação no documento é **URL pública + pasta para as imagens + nome do ficheiro**; a URL pública corresponde ao próprio endereço da ligação (não à pasta para as imagens).

**Exemplo**: endereço da ligação `https://nas.example.com:5006/photo/`, pasta para as imagens `blog/${year}`, URL pública `https://img.example.com/` (um site cuja raiz é a pasta partilhada photo do NAS). Depois de inserir `截图.png`, o ficheiro fica em `https://nas.example.com:5006/photo/blog/2026/截图-3fa2c91b.png` e o documento tem `![截图](https://img.example.com/blog/2026/截图-3fa2c91b.png)`.

Os ficheiros recebem nomes como no S3 (nome original, um hash de 8 caracteres, a extensão). Quando o servidor responde 503 ou 429 (demasiados pedidos, como o limite do Jianguoyun para contas gratuitas), a mensagem indica-o e quanto tempo esperar, e nenhum pedido lhe é enviado até lá.

### 5.4 Script do PowerShell

O script define uma função `Upload-Image`. O Typedown chama-a para cada imagem que carrega, passando o caminho completo da imagem; **a última linha que a função devolve** é o endereço da imagem.

```powershell
# Upload file and return URL
function Upload-Image($FilePath)
{
    return $FilePath
}
```

O que convém saber:

- É executado no Windows PowerShell 5.1 (`powershell.exe`), que vem com o Windows, e não no PowerShell 7
- Cada imagem tem no máximo 60 segundos; ultrapassar o tempo conta como falha
- Só a última linha não vazia da saída é tomada como endereço; tudo o que for escrito antes é ignorado
- Para comunicar um erro, faça o script lançar uma exceção (`throw "..."`); a mensagem aparece na caixa de diálogo de erro
- Use **Importar de ficheiro / Guardar em ficheiro** para gerir o script

**Exemplo 1: linha de comandos do PicGo**

Instale primeiro o [Node.js](https://nodejs.org/), depois execute `npm install picgo -g` para instalar a versão de linha de comandos do PicGo (PicGo-Core) e configure o seu serviço de alojamento de imagens com `picgo set uploader`. A **aplicação de ambiente de trabalho** do PicGo não inclui o comando `picgo`, por isso este exemplo não funciona com ela tal como está.

```powershell
function Upload-Image($FilePath)
{
    $out = picgo upload "$FilePath" 2>&1 | Out-String
    $url = ($out -split "`r?`n" | Where-Object { $_ -match '^https?://' } | Select-Object -Last 1)
    if (-not $url) { throw "PicGo 没有返回网址：$out" }
    $url.Trim()
}
```

**Exemplo 2: a API HTTP de um serviço de alojamento de imagens próprio** (aqui uma API que devolve o JSON `{"url": "..."}`)

O `curl.exe` vem com o Windows 10 (1803 e posteriores) e o Windows 11; não é preciso instalar nada. Atenção: tem de escrever `curl.exe`, porque no PowerShell `curl` sozinho é outro comando. Substitua `YOUR_TOKEN` pelo token que o seu serviço de alojamento de imagens lhe deu.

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

**Exemplo 3: copiar para a pasta de um site ou para uma pasta sincronizada**

Usa apenas comandos integrados do PowerShell; não é preciso instalar nada.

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

**Exemplo 4: rclone (funciona com dezenas de serviços de nuvem e de armazenamento)**

Transfira primeiro o rclone de [rclone.org](https://rclone.org/downloads/), coloque-o no PATH e use `rclone config` para configurar um remoto chamado `myremote`.

```powershell
function Upload-Image($FilePath)
{
    $name = [IO.Path]::GetFileName($FilePath)
    rclone copyto "$FilePath" "myremote:images/$name" 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "rclone 上传失败" }
    "https://img.example.com/images/$name"
}
```

### 5.5 Ficheiro → Carregar imagens locais

Carrega todas as **imagens locais** do documento atual e substitui o seu endereço no documento pelo endereço Web:

- Abrange `![](...)`, imagens no estilo de referência e `<img src="...">`; os endereços Web, as imagens `data:` e tudo o que estiver dentro de blocos de código ficam como estão
- Um ficheiro que apareça várias vezes no documento é carregado só uma vez
- A substituição é feita num só passo, por isso **uma só anulação (Ctrl+Z) repõe todos os caminhos locais**
- As imagens que não for possível carregar ficam como estavam, e os motivos são listados no fim

**Histórico de carregamentos**: uma imagem já carregada com a mesma configuração não é carregada de novo; é usado o endereço anterior. Se eliminar ficheiros no seu serviço de alojamento de imagens, vá a **Definições → Imagem → Histórico de carregamentos** e clique em «Limpar» para que voltem a ser carregados da próxima vez.

Quando usa **Partilhar no HedgeDoc** num documento com imagens locais, o Typedown pergunta primeiro se as quer carregar: os leitores da nota não conseguem ver ficheiros que estão no seu computador.

---

## 6. Temas

Mude de tema em **Ver → Tema**: Claro, Escuro, Preto (OLED), além de vários esquemas de cores integrados (Sepia, Solarized Light, Solarized Dark, Nord, Dracula, Gruvbox Dark).

**Temas personalizados**:

- **Ver → Tema → Tema personalizado…** abre o criador de temas; ajuste as cores e exporte o CSS
- Coloque o ficheiro CSS na pasta de temas (nas versões do instalador e portátil, é `文档\Typedown\themes\`, ou seja, `Documentos\Typedown\themes\`; a versão da Store guarda-a nos dados da aplicação, em `LocalState\themes\`; **Definições → Aparência → Abrir a pasta de temas** abre-a diretamente) e depois clique em **Ver → Tema → Recarregar temas**, e o novo tema aparece no menu
- A cor de destaque definida num tema também é usada nas marcas de seleção da estrutura e da árvore de ficheiros, e nos interruptores, botões e caixas de verificação das definições e das caixas de diálogo; um tema sem cor de destaque usa a cor de destaque do Windows

---

## 7. Exportar, imprimir e partilhar

- **Ficheiro → Exportar**: HTML, PDF (com marcadores), texto simples. Os formatos e as opções de exportação definem-se em **Definições → Exportação**. Quando uma exportação termina, a janela indica onde foi guardada, com **Abrir** e **Abrir localização do ficheiro**; **Definições → Exportação → Após exportar** pode, em vez disso, abrir o ficheiro ou a pasta dele
- **Ficheiro → Imprimir**: Alt+Shift+P
- **Ficheiro → Partilhar no HedgeDoc…**: publica o documento num servidor HedgeDoc e dá-lhe uma ligação

### 7.1 Enviar para o telemóvel

Leia no telemóvel o documento que está a editar: no PC, escolha **Ficheiro → Exportar → Enviar para o telemóvel** (ou o ícone do telemóvel na barra de estado), e a aplicação Typeleaf Markdown no telemóvel recebe-o. As fórmulas e os diagramas são compostos no PC antes de seguirem, por isso o telemóvel mostra-os sem ligação.

- **Vários de uma vez**: arraste documentos do Explorador de Ficheiros ou da barra lateral para a área de edição e largue-os na faixa **Enviar para o telemóvel** em baixo, ou selecione vários na barra lateral e, com o botão direito, escolha **Enviar n documentos para o telemóvel…**. Um cartão pergunta primeiro; depois são enviados um a um em segundo plano.
- **Adicionar um telemóvel**: **Ficheiro → Exportar → Leitura no telemóvel…** mostra um código QR; leia-o com a aplicação do telemóvel. Se o telemóvel não o conseguir ler, escolha **Não consegue ler? Use um código de emparelhamento** e escreva as 8 letras no telemóvel. O código QR esconde-se ao fim de cerca de um minuto e funciona uma única vez, durante 10 minutos.
- **Cifragem**: os documentos são cifrados no PC e passam pelo servidor de retransmissão do Typeleaf, que só guarda texto cifrado e o apaga assim que todos os telemóveis o tiverem recebido, no máximo ao fim de 15 dias.
- **Antes do primeiro envio**: o servidor de retransmissão é gerido pelo Typeleaf (uma versão desta aplicação publicada na Microsoft Store) e é gratuito dentro dos seus limites, mas nem a disponibilidade nem a fiabilidade são garantidas; também pode enviar através do seu próprio armazenamento WebDAV ou S3 (sem os limites do servidor de retransmissão): em **Leitura no telemóvel…**, em «Para onde vão os documentos», clique em **Alterar…**. Da primeira vez, a aplicação avisa disso e só se liga depois de escolher **Ativar**.
- **Várias versões no mesmo PC** (Typedown e Typeleaf, ou a do instalador e a da Store): cada uma tem a sua própria caixa de entrada e os seus emparelhamentos, separados das outras; o mesmo telemóvel pode adicionar cada uma delas, e lista-as como PCs diferentes.
- **Desativar**: desligar **Definições → Exportação → Enviar para o telemóvel** esconde todas as entradas (os menus, os menus do separador e do ficheiro, o ícone da barra de estado); nesse caso, nada é enviado para o servidor de retransmissão.
- **Remover um telemóvel**: escolha **Remover** ao lado dele em **Leitura no telemóvel…**. A chave muda então: um telemóvel removido não consegue ler nada do que for enviado depois.

Instalar a aplicação do telemóvel, como funcionam o envio e a receção, limites e resolução de problemas: [Guia de Enviar para o telemóvel](user-guide.phone.pt.md).

---

## 8. Pastas remotas (WebDAV / S3)

Navegue, abra e guarde os ficheiros Markdown de um NAS, do Jianguoyun, do Nextcloud ou de um armazenamento compatível com S3 (R2, OSS, COS, MinIO e outros) diretamente na barra lateral.

### 8.1 Adicionar uma pasta remota

1. Clique na seta ao lado do nome da pasta, no topo da barra lateral, e escolha **Adicionar pasta remota…**.
2. Ainda não guardou nenhuma ligação? A caixa de diálogo só tem **Nova ligação…**: introduza o endereço do servidor, o nome de utilizador e a palavra-passe, escolha **Testar ligação** e depois **Guardar**; regressa à caixa de diálogo com essa ligação escolhida.
3. Escolha a ligação (e, no S3, o bucket) e clique numa pasta para entrar nela; **Adicionar** usa a pasta mostrada acima da lista. Confirme o nome que a barra lateral vai mostrar e escolha **Adicionar**. Ao adicioná-la, verifica-se se o servidor consegue impedir que dois dispositivos sobrescrevam as alterações um do outro.
4. A pasta abre-se na barra lateral.

Quando algo o impede, a mensagem tem o botão que resolve o problema: **Editar ligação…** (uma palavra-passe errada, um endereço errado) ou **Tentar novamente** (o servidor não respondeu). Uma pasta que pode ser lida mas não escrita pode ser adicionada na mesma: o botão passa a **Adicionar só de leitura**. Em **Definições → Armazenamento na nuvem**, cada ligação tem também **Adicionar uma pasta à barra lateral…**.

A partir daí, fica nesse menu com as pastas recentes: um clique põe a barra lateral nela; clique com o botão direito para **Remover da lista** (os ficheiros no servidor não são alterados). **Definições → Armazenamento na nuvem** também lista as pastas remotas de cada ligação.

### 8.2 Navegar

- Uma pasta é listada quando a abre, um nível de cada vez; «A carregar…» só aparece se demorar mais de um segundo, e fechar a pasta interrompe a listagem.
- Nada é atualizado por temporizador: o botão de atualizar no topo da barra lateral, ou F5, volta a listar os níveis abertos; quando a janela volta ao primeiro plano, os níveis não listados há mais de 2 minutos são listados de novo.
- Um nível com mais de 1000 itens mostra primeiro 1000; **Mostrar mais …**, no fim, mostra o resto.
- Quando não é possível aceder ao servidor, a última lista mantém-se e indica quando foi obtida; clique nessa linha para tentar novamente. Depois de reiniciar sem rede, continua a ver a última lista e pode abrir os ficheiros que já transferiu.

### 8.3 Abrir e guardar

- Clique ou faça duplo clique para abrir, como com os ficheiros locais. O ficheiro é transferido para uma cópia de trabalho neste PC; as imagens que o documento indica por um caminho relativo vêm com ele.
- Guardar grava sempre primeiro neste PC e carrega o ficheiro em segundo plano: **Ctrl+S** carrega-o de imediato; com a gravação automática ativada, o carregamento acontece 3 segundos depois de parar de escrever, e no máximo a cada 30 segundos para o mesmo documento. Continua a editar enquanto carrega; nada fica à espera da rede.
- Um pequeno emblema de nuvem antes do nome de um separador assinala um documento remoto (o botão de pasta da barra lateral também o tem); ↑ assinala um carregamento à espera ou em curso, ! algo que precisa de si. A barra de estado indica «Guardado em X · hora», «Guardado neste PC, à espera de carregamento (motivo)» e assim por diante; clique nela para tentar novamente.
- Quando não é possível aceder ao servidor, o texto fica neste PC e é carregado mais tarde automaticamente; ao sair, espera-se no máximo mais 5 segundos, e o que faltar é carregado no próximo arranque.
- Quando outra pessoa (ou outro dispositivo) alterou o ficheiro no servidor, é-lhe perguntado: **Manter a minha** ou **Recarregar**; a versão que não manteve vai para a pasta Kept e, depois de recarregar, Ctrl+Z repõe as suas alterações. Se não alterou nada, a versão mais recente no servidor é carregada automaticamente; com **Recarregar automaticamente em alterações externas** desativado nas Definições, um aviso indica que existe uma e oferece **Recarregar**.
- **Ficheiro → Guardar como remoto…** guarda o documento atual numa pasta remota (se ainda não houver nenhuma, propõe primeiro **Adicionar pasta remota…**).

### 8.4 Ficheiros e pesquisa

- Clique com o botão direito numa pasta remota para Novo ficheiro, Nova pasta, Renomear e Eliminar (é eliminado no servidor e não vai para a Reciclagem; antes, a cópia neste PC é guardada em Kept). Um ficheiro tem também **Transferir uma cópia…** e **Copiar endereço remoto** (sem a palavra-passe).
- Arrastar um ficheiro remoto para outra pasta da mesma localização move-o; arrastar ficheiros do Explorador de Ficheiros para uma pasta remota carrega cópias e, se já existir um com o mesmo nome, pergunta o que fazer (Substituir, Manter ambos ou Ignorar).
- A pesquisa da barra lateral também funciona em pastas remotas: os nomes de ficheiro são procurados também nas pastas ainda não abertas (no máximo 200 pastas, e pode pará-la); o conteúdo só é pesquisado nos ficheiros já transferidos, até escolher **Pesquisar o conteúdo de toda a pasta remota…**, que transfere os restantes para os pesquisar e, quando são muitos, indica-lhe antes quanto é, aproximadamente.
- A **Abertura rápida** (Ctrl+P) numa pasta remota apresenta os ficheiros das pastas já abertas, sem voltar a consultar o servidor.

---

## 9. Perguntas frequentes

**As imagens não aparecem**

- Imagens locais: verifique se o caminho está correto em relação à pasta do documento; enquanto o documento não tiver sido guardado, os caminhos relativos baseiam-se na «Pasta raiz predefinida das imagens»
- Imagens da Web: verifique se o endereço abre num navegador

**O carregamento de imagens falha**

- Experimente primeiro **Testar carregamento** na página da configuração e leia a mensagem de erro
- Confirme que o interruptor «Ativar» da configuração está ligado e que ela está selecionada em **Definições → Imagem → Carregar com**
- S3: verifique o Endpoint, a Region, as permissões das chaves e a definição de leitura pública do bucket; com uma ligação guardada, use **Editar → Testar ligação** em **Definições → Armazenamento na nuvem**
- WebDAV: quando indicar que a pasta não foi encontrada, verifique se o endereço da ligação termina com o nome da pasta partilhada e `/` (por exemplo `https://nas:5006/share/`); quando o servidor estiver a recusar pedidos por agora, tente de novo depois do tempo que ele indicar
- Quando indicar que o armazenamento na nuvem usado por este carregamento já não está guardado: a ligação foi removida em **Definições → Armazenamento na nuvem**; escolha outra na configuração de carregamento
- PowerShell: confirme que a última saída do script é o endereço; pode primeiro executar `Upload-Image 'C:\某张图片.png'` à mão numa janela do PowerShell e ver o resultado

**Documentos longos abrem devagar ou aparecem mal**

- Um documento longo é desenhado progressivamente: abre no sítio onde o deixou, e o resto é desenhado em segundo plano. Se algo parecer errado enquanto abre, desative **Definições → Editor → Desenhar documentos longos progressivamente** para o desenhar todo de uma vez
- **Prever o esquema de documentos longos (experimental)** (na mesma página): a barra de deslocamento e os saltos a partir da estrutura ficam mais precisos em documentos longos

**Comunicar um problema**

Use os itens de feedback do menu **Ajuda** (também disponíveis no botão **Enviar feedback** em **Definições → Sobre**). Indique o número da versão e os passos para reproduzir o problema: a versão está na página **Definições → Sobre**; clique em **Abrir pasta de registos** nessa página e anexe o `debug.log` que lá está. O registo fica no seu computador e nunca é carregado automaticamente.
