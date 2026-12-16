# Guia de Enviar para o telemóvel

O Typedown pode enviar o documento Markdown que está a editar para o seu telemóvel, para o ler lá. O PC trata da composição (fórmulas, Mermaid e outros diagramas, realce de código) e o telemóvel apenas mostra o resultado; assim, o que lê no telemóvel corresponde a uma exportação feita no PC e, depois de recebido, funciona sem ligação. A aplicação do telemóvel serve apenas para ler; não edita.

Por enquanto, a aplicação do telemóvel só está em inglês e chinês, por isso os botões dela são indicados aqui em inglês.

## Preparação

1. Instale a aplicação **Typeleaf Markdown** no telemóvel (Android 8.0 ou posterior). Onde a obter (Google Play ou diretamente o APK): https://typeleaf.uk/phone
2. No PC, abra o Typedown e escolha **Ficheiro → Exportar → Leitura no telemóvel…**. Se ainda não tiver adicionado nenhum telemóvel, a janela passa diretamente para **Adicionar um telemóvel** e mostra um código QR (um pequeno por baixo serve apenas para abrir a página de transferência da aplicação; não é para emparelhar). Se já houver telemóveis adicionados, mostra primeiro a lista deles; **Adicionar um telemóvel** mostra o código QR.
3. Na aplicação do telemóvel, escolha **Scan pairing code** (Ler código de emparelhamento) e leia o código QR do PC. Quando o telemóvel indicar que o PC foi adicionado e a janela do PC mostrar que foi adicionado um telemóvel, está tudo pronto.

O código QR é a chave da caixa de entrada deste PC: esconde-se ao fim de cerca de um minuto (**Mostrar um novo código QR** mostra outro) e funciona uma única vez, durante 10 minutos. Não lhe tire uma captura de ecrã nem o envie a ninguém. O código QR e o código de emparelhamento aparecem um de cada vez, e a ligação por baixo alterna entre eles; **Cancelar** volta à lista de telemóveis.

### Se o telemóvel não conseguir ler o código

- **Código de emparelhamento**: na janela **Leitura no telemóvel…** do PC, escolha **Não consegue ler? Use um código de emparelhamento**; o código QR dá lugar a 8 letras, por exemplo `KQPM-TXRD` (**Usar antes o código QR** volta atrás). No telemóvel, escolha **Enter pairing code** (Introduzir código de emparelhamento) e escreva-as (maiúsculas ou minúsculas, tanto faz; o hífen é opcional). Um código de emparelhamento funciona uma única vez, durante 10 minutos; uma tentativa errada inutiliza-o, e terá de obter um novo no PC. Mantenha a janela do PC aberta durante o emparelhamento.
- **Paste pairing text** (Colar texto de emparelhamento): o texto do código QR também pode chegar ao telemóvel por outra via e ser colado com **Paste pairing text**.

Um PC pode adicionar vários telemóveis e um telemóvel pode adicionar vários PCs (até 8 dispositivos por caixa de entrada, incluindo o PC). O lápis ao lado de um telemóvel na lista dá-lhe um nome (guardado apenas neste PC).

### Enviar através do seu próprio armazenamento na nuvem

Em vez do servidor de retransmissão predefinido, pode usar o seu próprio armazenamento WebDAV (Nextcloud, um NAS, Jianguoyun…) ou compatível com S3 (Cloudflare R2, MinIO, Aliyun OSS, Tencent COS…):

1. Em **Definições → Armazenamento na nuvem**, escolha **Adicionar armazenamento na nuvem…**, preencha um nome, o endereço, o nome de utilizador e a palavra-passe (no S3: o ponto final, a região e a chave de acesso), escolha **Testar ligação** e depois **Guardar**. As palavras-passe e as chaves ficam guardadas neste PC, cifradas para a sua conta Windows; remover uma ligação nessa página não apaga nada no armazenamento.
2. Em **Leitura no telemóvel…**, escolha **Alterar…** no topo, selecione esse armazenamento em **Para onde vão os documentos**, indique a pasta da caixa de entrada dos telemóveis (no S3, também o bucket) — recomenda-se que os telemóveis usem outras credenciais — e escolha **Guardar e usar**. Se ainda não tiver adicionado nenhum armazenamento, **Adicionar armazenamento na nuvem…** abre a página das definições, e **Voltar a Leitura no telemóvel** permite continuar depois de o adicionar.
3. Ao adicionar um telemóvel, é pedida primeiro uma frase-passe para o código QR (6 caracteres ou mais) e depois escolhe **Mostrar código QR**; depois de ler o código, escreva a mesma frase-passe no telemóvel. O código é denso: se o telemóvel não o conseguir ler, **Mostrar maior** (ou um clique no código) fá-lo ocupar a janela toda; um clique em qualquer sítio ou Esc fecha-o.

Alguns serviços limitam os pedidos (as contas gratuitas do Jianguoyun, cerca de 600 em 30 minutos) e, acima disso, respondem 503 durante algum tempo. O PC procura um novo telemóvel a cada 5 segundos, apenas enquanto estiver a ser mostrado um código QR ou um código de emparelhamento; ao receber 503, para, explica o motivo no topo da janela e, passados alguns minutos, volta a funcionar.

## Envio

- Com o documento aberto, escolha **Ficheiro → Exportar → Enviar para o telemóvel**, ou o ícone do telemóvel na barra de estado (transforma-se num anel durante o envio). Um cartão no canto superior direito indica que está a enviar e depois mostra o resultado.
- Enviar o mesmo documento novamente atualiza-o no telemóvel, que guarda a versão anterior (**Previous version** (Versão anterior) no menu do documento).
- **Imagens**: as imagens junto ao documento e noutros locais deste PC seguem com ele (no máximo 8 MB cada, cerca de 9 MB no total; as que excederem o limite ficam de fora e o resultado indica-o). As imagens da Web não são incluídas, e o telemóvel só as carrega quando escolher **Load web pictures** (Carregar imagens da Web) no menu do leitor.
- **Um documento novo por guardar** também pode ser enviado; enviá-lo novamente enquanto continuar aberto atualiza o mesmo documento.

### Vários de uma vez

- **Arrastar para a área de edição**: arraste um ou mais ficheiros Markdown ou de texto (ou uma pasta: os ficheiros diretamente nela) do Explorador de Ficheiros ou da barra lateral para a área de edição. Aparecem nela duas zonas, **Abrir** e uma faixa **Enviar para o telemóvel** ao longo do fundo; a que está sob o ponteiro fica realçada. Largados em **Enviar para o telemóvel**, os ficheiros vão primeiro para um cartão, nunca diretamente para o telemóvel; largados em **Abrir**, abrem como antes.
- **Vários na barra lateral**: Ctrl+clique seleciona ficheiros um a um, Shift+clique uma sequência deles; clique com o botão direito num deles e escolha **Enviar n documentos para o telemóvel…**.
- **O cartão**: cada documento com o nome e o tamanho. Cada um é verificado primeiro (composto, imagens empacotadas), e o envio fica disponível quando todos estiverem prontos; um que não possa seguir aparece a cinzento com o motivo (demasiado grande, não pode ser lido, acima do limite de tamanho por documento ou do número de hoje). Através do servidor de retransmissão, indica também quantos deles podem ser enviados. Um documento com alterações por guardar segue tal como está no editor. Com dois ou mais telemóveis, marque aqueles para onde enviar. Escolha **Enviar n**.
- **Durante o envio**: os documentos são compostos e enviados em segundo plano, um a um, sem mudar de separador, e pode continuar a editar. A barra de estado mostra «A enviar 2/5» junto ao ícone do telemóvel, com um botão para parar. No fim, um aviso lista cada resultado; **Reenviar os não enviados (n)** envia os restantes. Fechar a última janela durante o envio pergunta primeiro: continuar a enviar, ou parar e fechar.
- Até 20 de cada vez: se largar mais de 20, nenhum é enviado, por isso largue-os em grupos mais pequenos. Os ficheiros que não sejam Markdown nem texto ficam de fora.

## Receber e ler no telemóvel

- **Receção**: o telemóvel procura documentos novos quando abre a aplicação ou volta a ela, e quando puxa a lista para baixo.
- **A lista**: os mais recentes primeiro, os favoritos no topo; pesquise títulos, PCs, nomes de ficheiro e texto; deslize para a esquerda para eliminar (com **Undo** (Anular)); o menu de cada documento tem **Favourite** (Favorito), **Previous version** (Versão anterior), **Share Markdown** (Partilhar Markdown) e **Delete** (Eliminar).
- **Leitura**: a barra desaparece à medida que lê para baixo e volta quando desloca para cima ou toca no texto; tem o índice e um menu. As definições de leitura ajustam o tamanho do texto, o espaçamento entre linhas e o tema (sistema, claro, escuro, sépia). Toque numa imagem para a ver em ecrã inteiro e afaste os dedos para ampliar; as ligações Web abrem no navegador do telemóvel. Um documento abre onde o deixou.

## Privacidade e segurança

- Os documentos são cifrados no PC com uma chave gerada aleatoriamente (AES-256-GCM) e passam pelo servidor de retransmissão do Typeleaf, que só guarda o texto cifrado e não o consegue ler; não é preciso criar conta.
- O servidor de retransmissão apaga o conteúdo cifrado assim que todos os telemóveis emparelhados confirmam a receção. Com a quota gratuita, os documentos por receber são guardados durante um máximo de 3 dias.
- As chaves, os tokens e os documentos ficam no PC e no telemóvel; os dados do telemóvel ficam excluídos das cópias de segurança do sistema. A opção **App lock** (Bloqueio da aplicação) da aplicação do telemóvel pede o bloqueio de ecrã do telemóvel ao abrir e esconde o conteúdo nas aplicações recentes e nas capturas de ecrã.

## Remover e voltar a adicionar

- **Remover um telemóvel no PC**: escolha **Remover** ao lado dele em **Leitura no telemóvel…**. O PC muda a chave e envia a nova aos restantes telemóveis; o telemóvel removido não consegue ler nada do que for enviado depois. A lista dele indica que o PC o removeu; leia um novo código para o voltar a adicionar.
- **Remover um PC no telemóvel**: **Settings → PCs → Remove** (Definições → PCs → Remover): o telemóvel deixa de receber desse PC.

## Limites

- **Gratuito**: uma caixa de entrada guarda até 5 MB ainda não recolhidos, durante até 3 dias; um documento (com imagens) pode ter até 2 MB cifrado; até 20 documentos por dia.
- Estes são os limites gratuitos; uma edição que ofereça limites maiores descreve-os no seu próprio guia.
- Enviar e receber precisam de rede; ler o que já chegou, não.

## Resolução de problemas

- **O código já foi usado ou expirou**: escolha **Mostrar um novo código QR** ou **Obter um novo código** no PC.
- **O armazenamento está a recusar pedidos por agora (503)**: muito provavelmente, houve mais pedidos do que o serviço permite; tente novamente daqui a alguns minutos.
- **O telemóvel indica que um PC o removeu**: volte a mostrar um código QR nesse PC e leia-o.
- **Nada chega**: puxe a lista para baixo para verificar de novo; se continuar sem chegar nada, confirme que o PC indicou que o documento foi enviado e que este telemóvel ainda está na lista de **Leitura no telemóvel…** no PC.
- **O telemóvel indica que alguns documentos precisam de uma atualização da aplicação**: o PC usou um formato mais recente; atualize a aplicação do telemóvel.
- **O PC indica que está a concluir uma mudança de chave depois de remover um telemóvel**: ainda não foi possível enviar a nova chave; os envios aguardam até que seja enviada, e volta a tentar assim que houver ligação.
- **O PC indica que o emparelhamento se perdeu e propõe recomeçar**: não é possível ler a chave da caixa de entrada guardada neste PC; depois de **Recomeçar**, volte a adicionar os seus telemóveis.
