# WOW Player

Reprodutor de música para Windows, macOS e Linux com forma de onda interativa, equalizador de 10 bandas, controles de graves, agudos, largura estéreo e velocidade, 26 perfis de fones e painéis destacáveis. Ouça seus arquivos locais sem internet ou abra uma rádio por URL.

![WOW Player no Linux com o perfil AKG K52 e o osciloscópio estéreo](docs/wow-linux.png)

## Baixar o WOW Player

Escolha a versão para seu computador. Os pacotes de teste não incluem músicas. Depois de abrir o player, adicione uma pasta e dê dois cliques em uma faixa.

| Sistema | Download | Como abrir |
| --- | --- | --- |
| Windows x64 | [ZIP portátil 0.2.0 Beta](https://github.com/gorigamia/wow-player/releases/download/v0.2.0/WOW-Player-x64.zip) | Extraia a pasta inteira e execute `WOW Player.exe` mantendo as DLLs ao lado dele. |
| macOS com Apple Silicon (M1 ou posterior) | [ZIP Apple Silicon](https://github.com/gorigamia/wow-player/releases/download/v0.1.0/WOW-Player-macOS-Apple-Silicon.zip) | Extraia e arraste `WOW Player.app` para Aplicativos. |
| macOS com processador Intel | [ZIP Intel](https://github.com/gorigamia/wow-player/releases/download/v0.1.0/WOW-Player-macOS-Intel.zip) | Extraia e arraste `WOW Player.app` para Aplicativos. |
| Ubuntu e Debian | [Pacote .deb](https://github.com/gorigamia/wow-player/releases/download/v0.1.0/wow-player_0.1.0-1_all.deb) | Veja os comandos abaixo. |
| CachyOS e Arch | [Pacote do pacman](https://github.com/gorigamia/wow-player/releases/download/v0.1.0/wow-player-0.1.0-1-any.pkg.tar.zst) | Veja os comandos abaixo. |

### macOS

No menu Apple, abra **Sobre Este Mac** para identificar o processador. Os aplicativos foram empacotados no macOS 15 com assinatura local ad hoc. Sem certificado Developer ID e notarização da Apple, o macOS pode bloquear a primeira abertura. A versão para Mac usa a interface Qt do Linux. Os atalhos podem aparecer com ⌘ no lugar de Ctrl. Veja o [código usado nesta compilação](https://github.com/gorigamia/wow-player/tree/5681256) e o [registro dos testes](https://github.com/gorigamia/wow-player/actions/runs/50645062496).

### Linux

Escolha o pacote do seu sistema na [versão 0.1.0](https://github.com/gorigamia/wow-player/releases/tag/v0.1.0). Os instaladores não incluem músicas. Na pasta do download, execute o comando correspondente. A instalação pode precisar de internet para obter as dependências.

**Ubuntu 24.04 e Debian com PyQt6 6.4 ou superior** · [Baixar .deb](https://github.com/gorigamia/wow-player/releases/download/v0.1.0/wow-player_0.1.0-1_all.deb)

```sh
sudo apt install ./wow-player_0.1.0-1_all.deb
```

**CachyOS e Arch Linux** · [Baixar pacote do pacman](https://github.com/gorigamia/wow-player/releases/download/v0.1.0/wow-player-0.1.0-1-any.pkg.tar.zst)

```sh
sudo pacman -U ./wow-player-0.1.0-1-any.pkg.tar.zst
```

Abra **WOW Player** pelo menu de aplicativos ou execute `wow-player`. Clique em **+ Pasta**, selecione uma pasta de músicas e dê dois cliques em uma faixa. Para pular para outro trecho, clique na forma de onda.

Os pacotes foram testados com saída de áudio virtual no Ubuntu 24.04 e no Arch Linux. A versão Linux usa Qt 6 e FFmpeg. Consulte o [guia do Linux](cachyos/README.md) para atalhos, recursos e limitações. Para gerar o pacote Debian a partir do código, execute `sh cachyos/build-deb.sh` em uma distribuição com `dpkg-deb`.

## Windows

Player local para Windows x64, feito com C# e WPF. Execute bin\WOW Player.exe mantendo as DLLs ao lado dele. A reprodução local funciona sem internet.

## Gravação de rádio no Windows

Na compilação com gravador, abra **Ctrl+P → Gravações → Escolher pasta** e salve. O padrão é **Músicas → WOW Player → Gravações**. Conecte a rádio e use **● Gravar** ou **Ctrl+R**. Pressione novamente para encerrar e use **Gravações** para abrir a pasta. Trocar de estação, desconectar ou fechar o player também finaliza a gravação.

Cada sessão gera um arquivo FLAC de 16 bits. O player usa a data e hora locais de início e o nome personalizado da rádio, quando houver. Exemplo de caminho relativo:

```text
2026-12-21\Minha Rádio\2026-12-21 17-35-20 - Minha Rádio.flac
```

A captura acontece antes do volume, do equalizador e dos efeitos. O FLAC preserva o áudio decodificado na resolução de gravação. A qualidade original da transmissão ainda depende da emissora. O FFmpeg precisa ficar junto ao executável.

## Janela, visor e rádio

- Arraste as bordas ou os cantos do console e dos módulos flutuantes. F10 maximiza o conjunto na área útil e restaura a disposição anterior.
- **V** alterna entre espectro e oito modos de osciloscópio, incluindo sobreposição, centro/laterais e canais isolados. **Visor** permite configurar grade, sincronização, amplitude e janela de tempo de 5 a 40 ms, limitada pelas amostras disponíveis. **F11** abre o visor em tela cheia. O contador mede atualizações do desenho por segundo durante a reprodução. Em Ctrl+P é possível escolher um limite de 15 a 120 FPS.
- **Rádios** começa sem estações. Uma lista pessoal existente é mantida. Para ouvir, dê dois cliques ou selecione **Ouvir**. O quadrado no botão central interrompe o áudio. Anterior e próxima alternam as estações.
- Em **Rádios → Radio Browser**, pesquise por nome, gênero ou país (BR, PT etc.). A busca envia os filtros ao [Radio Browser](https://api.radio-browser.info/) e mostra até 50 resultados. **Adicionar** salva a seleção sem conectar. **Adicionar e ouvir** também inicia a reprodução.
- **+ Rádio** (Ctrl+L) aceita endereço HTTP ou HTTPS direto e listas M3U, M3U8, PLS, ASX ou XSPF. Para HLS, cole a URL do manifesto. **Importar** abre listas locais de endereços. Páginas de sites, imagens e conteúdo protegido não são transmissões. O player usa FFmpeg quando habilitado e disponível, com BASS como alternativa.
- **Editar** permite escolher nome e logo (PNG, JPEG ou BMP). A lista é gravada em `%LOCALAPPDATA%\WOW Player\radios.json`, incluindo o endereço completo. Evite links com credenciais. O bitrate exibido durante a reprodução é informado pela rádio ou estimado pelo decodificador, quando disponível.
- O player exibe os dados enviados pela emissora. Se faltar a capa, a busca opcional envia artista e título da transmissão ao catálogo da Apple. Desmarque a opção ao abrir a rádio para evitar essa consulta. Sem identificação suficiente ou correspondência, a capa pode ficar vazia.

## Pitch, fones e sugestão de EQ

- Arraste o knob de Pitch para cima ou para baixo, use a roda, as setas ou os botões − e +. Cada passo equivale a um semitom (st). A faixa é de −12 a +12. Dois cliques ou Home voltam a zero. A velocidade (0,50× a 12,00×) tem controle separado. Até 6× preserva o pitch; acima de 6× também altera o tom. O botão Reverso, no painel EQ, reproduz a faixa ao contrário. O Pitch altera a altura sem mudar a duração. Alguns formatos podem não aceitar esses processadores. O primeiro ajuste pode causar uma pausa breve ao abrir o processador.
- O botão Mono alterna entre a mistura dos canais e o áudio original. O ajuste é o mesmo de Ctrl+P → Reprodução.
- Fone começa em Sem correção. Para o AKG K52, escolha AKG K52. O perfil aplica a curva e −8 dB de pré-amplificação. O volume percebido pode mudar ao alternar perfis. Pitch, fone e mono são guardados ao fechar.
- Os controles deslizantes mantêm seu EQ manual. Os números arredondados e a curva representam o total do ajuste manual, da correção de fone e da sugestão da faixa, limitado a ±15 dB por banda. Passe o ponteiro em uma banda para ver os valores separados. Zerar limpa os controles manuais. Para desativar o perfil, escolha Sem correção.
- Analisar faixa lê até 16 trechos do áudio original local, sem enviar dados. O player compara a energia das bandas vizinhas e propõe correções de −3 a +2 dB. Ouvir ajuste ativa a sugestão e Desfazer ajuste restaura a curva anterior. A sugestão não é aplicada automaticamente e expira ao trocar de faixa. Silêncio ou pouca informação espectral podem não gerar uma sugestão.
- Os 26 perfis usam curvas FixedBandEQ do [AutoEq](https://github.com/jaakkopasanen/AutoEq/tree/master/results), adaptadas para filtros de uma oitava com a segunda banda em 63 Hz. Veja [os modelos e as fontes](Perfis.md) e AutoEq-LICENSE.txt. Escolha a impedância indicada no fone quando disponível. No KZ Sonata, leia as chaves de 1 a 4, com 0 para desligada e 1 para ligada. Há curvas para 0000, 0011, 1100 e 1111.

## Preferências • Ctrl+P

Use a engrenagem do console ou Ctrl+P em qualquer módulo. Salvar grava %LOCALAPPDATA%\WOW Player\preferencias.xml. Cancelar descarta as alterações do painel. O registro de extensões e a exportação de presets têm botões próprios de execução imediata.

- Geral controla janelas, bandeja, instância única e restauração da fila. Use %title%, %artist%, %album%, %year%, %track% ou %codec% nos títulos. A rolagem é para títulos compridos no visor.
- Atalhos globais ficam desativados inicialmente. Quando ativados, use Ctrl+Alt com as teclas escolhidas para reprodução, faixa e volume.
- Reprodução oferece ReplayGain por faixa, graves e agudos, largura estéreo, velocidade que preserva o pitch, mono, quantização de 24 bits e dither, pré-amplificação, compressor configurável por limiar e razão, limitador de pico, AGC opcional, reverb e crossfade automático. ReplayGain depende de tags disponíveis; o AGC nivela o sinal em tempo real e limita o ganho adicional. O limitador opcional reduz picos antes da saída; sem ele, ganhos positivos ainda podem saturar. A resolução final depende do dispositivo. O crossfade se limita a 48% da duração da faixa atual e requer arquivos com abertura rápida pelo BASS. Não há modo gapless dedicado.
- Equalizador importa e exporta .wowequalizer com dez bandas e ganho de entrada. Aplique as alterações com Salvar.
- Saída de áudio seleciona dispositivo, saída padrão do BASS ou DirectSound, taxa solicitada e buffer. Reinicie para aplicar. O dispositivo e o Windows podem impor outra taxa.
- Visual oferece as skins Vidro Aero e Console retrô, três temas, encaixe magnético, opacidade e escala. Reinicie para aplicar a escala. F11 abre o visor em tela cheia. Esc ou dois cliques fecham a visualização. O limite de FPS também controla a frequência de atualização do progresso; o desenho de forma de onda em tela cheia é limitado a 1280×720 para reduzir o custo de renderização.
- Biblioteca recebe notificações de arquivos novos, agrupa mudanças por dois segundos e confere as pastas a cada dez minutos para recuperar eventos perdidos. Tags e propriedades são lidas em lotes paralelos de até quatro arquivos e armazenadas em biblioteca.tsv; tamanho e data de modificação invalidam entradas antigas. Exclusões externas não apagam entradas automaticamente durante a sessão. O histórico é opcional e registra a contagem de reproduções em historico.tsv. Cada linha das buscas salvas cria um filtro dinâmico na árvore.
- Plug-ins de entrada controla os decodificadores BASS incluídos e o SoundFont. Reinicie após alterar os plug-ins. A conversão auxiliar pelo FFmpeg pode continuar abrindo arquivos se um plugin for desativado.
- Tipos de arquivo registra o WOW Player para as extensões de música e playlist escolhidas, apenas para o usuário atual. Escolha os padrões nas configurações do Windows. Não mova a pasta após o registro sem registrar novamente.
- Discord Rich Presence publica título e artista/álbum da faixa ou a estação e música ao vivo. Configure o Application ID e ative/desative o recurso nessa página; o Discord para desktop precisa estar aberto. O player envia somente os metadados da reprodução, nunca o áudio.
- O modo de instância única entra em vigor após reiniciar. As novas aberturas são encaminhadas à instância existente.

Não há suporte a skins ou plug-ins binários do Winamp, ASIO, WaveOut, WASAPI exclusivo, transmissão SHOUTcast, reprodução de vídeo ou gerenciamento dedicado de CDs e dispositivos portáteis.

## Console e biblioteca

- Use Pasta ou Ctrl+D para adicionar uma pasta e suas subpastas. Também é possível arrastar pastas até o player ou usar Ctrl+O para abrir arquivos. A janela de leitura conta os arquivos, depois mostra o percentual das tags processadas. Cancelar mantém os lotes já adicionados. Incluir uma pasta durante a reprodução preserva a faixa atual.
- A árvore agrupa a fila por pasta, artista e formato. Selecione Todas as faixas para desfazer o filtro da árvore. A busca combina título, artista e álbum. Clique no cabeçalho para ordenar e arraste as colunas para reorganizar.
- Com o áudio pausado, selecione uma faixa para carregar a prévia sem reproduzir. Use dois cliques ou Enter para tocar, Espaço para pausar e Delete para retirar da fila. Clique ou arraste na forma de onda para buscar. Ao abrir a fila salva, o player prepara a primeira faixa em pausa.
- A capa vem da tag ou de cover.jpg, folder.jpg, cover.png ou folder.png na pasta da música. Dados ausentes ou não reconhecidos aparecem como traços. O ReplayGain mostrado é o ganho da tag da faixa. Ative sua aplicação em Reprodução.
- Clique na estrela para marcar uma favorita. Use + Nova ao lado de Favoritas, digite um nome e pressione Enter para salvar as faixas visíveis como uma nova aba. Clique com o botão direito em uma linha para mudar sua participação nas listas. Use a roda sobre as abas para rolar. As listas guardam a ordem das faixas e as repetições. A fila, as favoritas e as listas são salvas ao sair em %LOCALAPPDATA%\WOW Player.
- O player abre com quatro janelas flutuantes encostadas. Arraste pelo título de Biblioteca, PLAYLIST ou EQ para mover só esse módulo. Aproxime as bordas a menos de 14 unidades do WPF para grudar. Para separar, afaste a janela de todas as bordas vizinhas.
- Arraste o título WOW PLAYER para levar as janelas conectadas, inclusive em cadeia. Segure Ctrl antes de arrastar para mover só o console e desativar o ímã durante o arraste.
- F7 alterna entre o modo unificado com divisórias ajustáveis e as janelas flutuantes alinhadas. Para destacar um painel do modo unificado, puxe o título dele. Dois cliques ou o botão no canto direito do módulo alternam entre janela própria e painel interno. Biblioteca, Fila e EQ mostram ou ocultam os painéis.
- F8 alterna a barra fina de 32 unidades do WPF. F9 alterna o card com capa. Ambos ficam sobre as outras janelas. O botão de camadas alterna a opacidade fora do ponteiro entre 64%, 82% e 100%.
- A paleta alterna entre Azul Aero, Verde e âmbar e Grafite laranja. O equalizador tem dez bandas de ±12 dB, curva de ajustes e perfis Graves, Rock, Voz e Jazz. Use Zerar para restaurar 0 dB.

## Playlists locais

- M3U ou Ctrl+O abre arquivos .m3u e .m3u8 em abas separadas. Também é possível soltá-los na janela. A leitura aceita UTF-8 ou Windows-1252, caminhos absolutos e caminhos relativos à pasta do arquivo. Endereços de streaming e faixas ausentes são ignorados.
- Use o disquete ou Ctrl+S para exportar as faixas visíveis em M3U ou M3U8 com UTF-8, caminhos absolutos e dados EXTINF. Dentro de uma playlist, Delete remove a entrada da lista. Na fila, remove a faixa da biblioteca local do aplicativo. Os arquivos originais permanecem no disco.

## Formatos

O seletor e a importação por arraste reconhecem 35 extensões.

- WAV, WAVE, AIF e AIFF para áudio PCM.
- MP1, MP2, MP3, OGG Vorbis, OGA e Opus para áudio comprimido.
- FLAC, WV (WavPack), APE (Monkey’s Audio) e M4A com ALAC para áudio sem perdas.
- WMA, AAC e M4A com AAC usam os componentes de mídia disponíveis ou o decodificador auxiliar.
- ATRAC sem proteção em AEA, OMA, OMG, AA3, AT3, AT3P, AT9, ATRAC e ATRAC3 depende do conteúdo do arquivo. Se o BASS não conseguir abrir uma faixa, o FFmpeg prepara um WAV temporário local em segundo plano. A conversão requer espaço em disco e pode atrasar o início da reprodução.
- DSF e DFF para áudio DSD convertido para PCM na reprodução.
- DOS e General MIDI em arquivos MID e MIDI. A compilação inclui [GeneralUser GS](https://github.com/mrbumpy409/GeneralUser-GS) de S. Christian Collins e o aviso GeneralUser-LICENSE.txt. Para trocar instrumentos, selecione um SoundFont em **Ctrl+P → Plug-ins de entrada** e reinicie. Um arquivo local default.sf2 tem preferência sobre o banco incluído quando o modo automático está ativo.
- SNES em SPC e Mega Drive em VGM, VGZ e GYM. O player aceita também NSF, NSFE, GBS, AY, HES, KSS e SAP conforme suporte do Game Music Emu. Quando o decodificador indicar várias trilhas no mesmo arquivo, use **Botão direito → Escolher trilha do jogo**. Use arquivos de música extraídos, sem ROM ou arquivo ZIP.
- Amiga e trackers em MOD, inclusive nomes do tipo mod.intro, XM, IT, S3M, MTM, MO3 e formatos adicionais do OpenMPT como MED e OKT. A leitura de formatos que dependem do FFmpeg requer a conversão auxiliar habilitada. O player prepara um WAV temporário em segundo plano e precisa de espaço em disco.

A extensão identifica o tipo esperado. A abertura depende do codec interno e de o arquivo estar íntegro e sem proteção. A forma de onda requer duração conhecida e decodificação com acesso à faixa.

## Compilação

Em PowerShell na pasta do projeto, execute .\build.ps1. Requer Windows x64 com .NET Framework 4.8 e tar.exe. A primeira compilação baixa ManagedBass 4.0.2 e [TagLibSharp 2.3.0](https://github.com/mono/taglib-sharp) (LGPL-2.1-only) do NuGet e os arquivos BASS, BASS_FX, BASSFLAC, BASSOPUS, BASSMIDI, BASSWV, BASSAPE, BASSALAC, BASSWMA, BASSDSD e BASSHLS da Un4seen para deps. As versões nativas são as dos pacotes disponíveis no momento do download. Os avisos dos componentes acompanham o executável. A compilação também extrai o FFmpeg 7.1 de imageio-ffmpeg 0.6.0 e inclui a GPLv3. Consulte [o código do FFmpeg](https://github.com/FFmpeg/FFmpeg/tree/n7.1) e os termos das bibliotecas antes de distribuir ou comercializar. A versão compilada fica em bin\atual. O executável e as janelas usam icons\wow-player.ico; para regenerá-lo a partir do desenho vetorial do script, execute powershell -ExecutionPolicy Bypass -File scripts\create-icon.ps1.

## Desempenho

O visor acompanha os quadros do WPF e respeita o limite de atualização em Ctrl+P. A atualização do progresso é separada da análise de áudio. O player dispensa a análise quando o visor está oculto. A tela cheia funciona também nos modos compactos.

A memória de formas de onda guarda até 96 faixas por sessão, com 640 picos por faixa. Trocar o arquivo invalida a entrada se mudar seu tamanho ou a data de modificação. A análise do osciloscópio limita o bitmap a 1280×720 e limpa os pixels por cópia de memória, evitando laços gerenciados sobre a tela inteira. A partir de 500 faixas, a busca espera 130 ms entre teclas. O player mantém o texto de busca enquanto as faixas estão na biblioteca. O cache persistente de tags evita reler metadados inalterados entre sessões.

O comando de teste & "..\bin\atual\WOW Player.exe" --benchmark executado na pasta deps cria um WAV estéreo de 30 segundos, usa a saída virtual e mede trabalho de interface fora da tela, releituras da onda e busca em 5 mil entradas sintéticas. O resultado fica em test-output\benchmark.txt. As alocações gerenciadas acumuladas não são o consumo de RAM. O teste não mede FPS, utilização real da GPU ou latência de uma placa de áudio.

## Verificação

Dentro de deps, execute & "..\bin\atual\WOW Player.exe" --test | Out-Null e consulte test-output\test.log. O teste usa a saída virtual do BASS, gera um WAV de 1 kHz, mede o ganho pelo espectro, verifica plugins, pitch e velocidade, persistência das novas opções e cache de tags, os picos de áudio, pausa, busca pela forma de onda e transições da fila e renderiza as janelas em PNG. Use uma pasta de teste separada porque os arquivos de test-output são sobrescritos.


O teste também verifica a gravação das listas e o reencaixe dos três painéis. Se tone.flac estiver presente em test-output, cria uma cópia de demonstração com tags e capa para verificar a prévia, os filtros e os três temas. Os testes usam arquivos sintéticos.








