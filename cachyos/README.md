# WOW Player para CachyOS · 0.1.0

Versão Linux em Python e Qt 6. Usa a saída de áudio padrão do desktop (48 kHz estéreo) e o FFmpeg do sistema. Os arquivos locais funcionam sem internet.

## Instalação

No terminal da pasta do pacote, execute `sudo pacman -U ./wow-player-0.1.0-1-any.pkg.tar.zst`. O pacote local é independente e não assinado. Abra WOW Player pelo menu ou execute `wow-player`. Para remover, use `sudo pacman -R wow-player`.

Para montar o pacote com o código-fonte, instale base-devel e execute `makepkg -si` como usuário normal dentro da pasta cachyos. Para executar a partir do código, instale as dependências listadas em PKGBUILD e rode `python wow.py`.

## Como usar

- Arraste músicas, pastas ou listas M3U, M3U8 e PLS para a janela. A leitura inclui subpastas. Clique duas vezes para tocar, clique na onda para buscar, use Espaço para pausar e Delete para retirar a linha selecionada. A busca filtra a visualização. A reprodução segue a fila completa. Ctrl+S salva a fila.
- Arraste o título da lista ou do equalizador para soltar e encaixar no console. Painéis reabre módulos ocultos. F8 alterna o mini-player, F10 maximiza e F11 abre o visor em tela cheia. O compositor controla o posicionamento e a opção de manter acima no Wayland.
- V alterna visores. Ctrl+P ajusta quadros e ampliação. O seletor de fone aplica o pré e as dez bandas. Veja Perfis.md. As quatro chaves do KZ Sonata usam 0 desligada e 1 ligada. O pitch vai de −12 a +12 semitons. Alterá-lo reinicia a decodificação na posição atual e reconecta rádios.
- Ctrl+L abre uma transmissão HTTP ou HTTPS. Aceita links diretos, listas M3U/PLS e HLS conforme suporte do FFmpeg. Páginas e serviços com DRM não são transmissões diretas. A busca de capas da rádio é opcional em Ctrl+P e consulta a Apple com o artista e título recebidos. O botão de pausa interrompe a rádio.
- A fila, incluindo URLs, é gravada em ~/.local/share/WOW Player/queue.json, e preferências em ~/.config/WOW/Player.conf, respeitando XDG. Evite URLs com credenciais.

## Limites desta primeira versão

Os formatos, incluindo ATRAC, dependem dos decodificadores instalados. Esta versão usa o encaixe nativo do Qt, sem magnetismo entre janelas independentes. Não inclui toda a versão WPF, em especial recomendação automática de EQ, monitoramento de pastas, crossfade e skins. A primeira abertura do equalizador com filtros pode demorar enquanto o SciPy carrega.

O teste `python test_linux.py` requer uma saída de áudio disponível. Para testes isolados use uma saída virtual e QT_QPA_PLATFORM=offscreen. O teste gera tons audíveis se a saída padrão for física.
