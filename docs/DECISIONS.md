# Decisões técnicas (ADR)

Formato: contexto → decisão → consequências. Datas: 2026-12-10 (v0.1.0) salvo indicação.

## ADR-001 — Stack: C# / .NET 10 / WPF / MVVM
**Contexto.** A sugestão do usuário foi avaliada. Ambiente: SDK 10.0.404 e Runtime Desktop 10 instalados.
**Decisão.** Manter .NET 10 LTS, WPF e MVVM com `CommunityToolkit.Mvvm` (geradores de código, sem reflexão pesada).
Sem contêiner de DI (composition root manual em `App.xaml.cs`): o grafo é pequeno.
**Alternativas.** WinUI 3 (pior suporte a janelas sem foco/tray e empacotamento mais pesado); WinForms (UI menos moderna);
Electron/Tauri (consumo de memória e superfície maiores). WPF atende "leve e moderno" com o tema Fluent nativo.
**Consequências.** Só Windows (requisito). `NotifyIcon` vem do WinForms (ADR-002).

## ADR-002 — Tema Fluent nativo do WPF e ícone de bandeja via NotifyIcon
**Decisão.** `Application.ThemeMode` (Fluent, .NET 9+) para claro/escuro/automático em vez de bibliotecas de UI
(WPF-UI, MahApps): zero dependências e segue o Windows. Ainda é API experimental → `WPF0001` suprimido apenas no App.
Bandeja: `System.Windows.Forms.NotifyIcon` (referência de framework, sem pacotes). Usings implícitos de WinForms/Drawing removidos.
**Consequência.** Se a API mudar em .NET futuro, trocar por WPF-UI isola-se em `ThemeService` e `App.xaml`.

## ADR-003 — Como ler e substituir o texto: área de transferência + SendInput
**Contexto.** Sem modificar o Discord nem usar APIs privadas, as opções são: UI Automation (o Chromium/Electron do
Discord expõe a árvore de acessibilidade só quando um leitor de tela é detectado — frágil), simulação de teclado + área
de transferência (universal), ou OCR (inadequado).
**Decisão.** `Ctrl+A`/`Ctrl+C` → traduzir → `Ctrl+V`, com: espera da liberação dos modificadores; sentinela para detectar
cópia vazia; backup/restauração da área de transferência; formatos `ExcludeClipboardContentFromMonitorProcessing`,
`CanIncludeInClipboardHistory=0`, `CanUploadToCloudClipboard=0` nos textos temporários; checagem de janela ativa
antes de colar/enviar; lista de aplicativos permitidos (padrão Discord).
**Riscos aceitos.** UIPI (Discord elevado), restauração "melhor esforço" de formatos privados, ~100–300 ms de latência
mínima. Seleção primeiro (`PreferSelection`) é opcional porque adiciona espera quando não há seleção.

## ADR-004 — Motores de tradução (avaliação em 2026-12-10)
Critério: gratuito, sem cartão/assinatura para o funcionamento básico, manutenção, licença, limites.

| Motor | Disponibilidade / limites | Licença / manutenção | Decisão |
|---|---|---|---|
| **Google `translate_a/single?client=gtx`** (não oficial) | Funciona sem chave via POST (testado ao vivo, texto multilinha e marcadores `[[QTn]]` preservados). **Sem limites ou termos publicados** para este endpoint; 429 intermitente observado no .NET e no curl em rajadas | Endpoint não documentado pode mudar/ser bloqueado | **Implementado na 0.1.0** como primeiro motor, com consentimento explícito, retries educados e aviso de que é não oficial |
| **DeepL API Free** | 500 mil caracteres/mês (documentação oficial); exige cadastro/chave. Exigência de cartão para verificação **não confirmada** — validar no cadastro | API oficial, mantida | Candidato 0.2.0 (opcional, chave via DPAPI) |
| **LibreTranslate** | Instância hospedada oficial agora exige chave **paga**; instâncias públicas de terceiros são instáveis/privacidade incerta | AGPLv3; self-host gratuito (Python) | 0.2.0/0.3.0 apenas como "URL de instância própria" |
| **Microsoft Translator (Azure F0)** | 2 mi caracteres/mês grátis, mas exige recurso Azure (conta, cartão provável); endpoint do Edge é não oficial | Serviço oficial | Opcional futuro; não atende "sem cartão" por padrão |
| **Argos Translate** | Offline; pacotes de idioma ~100 MB; qualidade moderada | Dual MIT/CC0 (README). Atividade incerta em 2026 (fórum questiona o futuro da dependência) | 0.3.0 (processo Python isolado ou serviço local) |
| **Ollama** | Local; **não instalado** nesta máquina; GTX 1650 4 GB → modelos ≤ 4B quantizados (ex.: `gemma3:4b` ≈ 3,3 GB, Phi-4 Mini Q4 ≈ 3,2 GB) | Licenças variam por modelo | 0.3.0; benchmark pt↔en com frases reais antes de recomendar um modelo |

**Privacidade do Google gtx.** Texto enviado em **POST** (corpo), nunca na URL. User-Agent genérico `QuickTranslate/<versão>`.
**Não** se disfarça o cliente nem se contornam limites (ver regras em CLAUDE.md): em 429/503 faz-se até 2 novas tentativas
(0,7 s e 2 s, respeitando `Retry-After` < 5 s) e depois mostra-se erro claro. Fontes consultadas: documentação do DeepL
(limites), página do projeto LibreTranslate, README do Argos, preços do Azure Translator e discussões da Google sobre o endpoint.

## ADR-005 — Proteção de conteúdo por marcadores com validação e fallback por segmentos
**Contexto.** Testado ao vivo: `[[QT0]]`, `{0}` e `<x0/>` sobrevivem ao Google; `QTX0Z` foi reordenado (palavra comum); `⟦0⟧` não é confiável.
**Decisão.** Marcadores `[[QTn]]`, validados (cada índice exatamente uma vez); tolerância a espaços/caixa
(`[[ qt0 ]]`); se falhar, tradução por segmentos (perde contexto, mas garante preservação).
**Consequência.** Preservação nunca depende de "o motor se comportar": no pior caso, qualidade menor, não conteúdo corrompido.

## ADR-006 — Persistência: JSON + DPAPI, consentimento por motor
`settings.json` legível e editável (enums como texto), escrita atômica. Segredos separados (`secrets.dat`, DPAPI
CurrentUser com entropia). Consentimento guardado como lista de ids de motor; revogável. Log só com metadados.

## ADR-007 — Testabilidade
Interfaces de Windows definidas no **Core**; o workflow completo é testado com `FakeDesktop` (clipboard + teclado) e
`FakeForeground`. HTTP testado com `StubHandler`. Camada Windows validada manualmente e com testes ponta a ponta
descartáveis (veja `docs/TESTING.md`).

## ADR-008 — Pasta de dados redirecionável (`QUICKTRANSLATE_DATA_DIR`)
Permite modo portátil e testes isolados sem tocar nas configurações reais.

## ADR-009 — Atalhos padrão
`Ctrl+Alt+T` (traduzir) e `Ctrl+Alt+Enter` (traduzir e enviar, desativado). Combinações com `Ctrl+Alt` = `AltGr` em
alguns teclados; `T` não produz caractere no ABNT2. Registro via `RegisterHotKey` com `MOD_NOREPEAT`; conflitos são
exibidos na tela de Atalhos e como aviso na janela principal.

## ADR-010 — Restrição a aplicativos ligada por padrão
Um atalho global enviando `Ctrl+A/C/V` para o aplicativo errado é perigoso (em terminais, `Ctrl+C` interrompe
processos). Padrão: somente Discord/PTB/Canary; o usuário amplia explicitamente.

## ADR-011 — Licença MIT
Não especificada pelo usuário; MIT escolhida por ser permissiva e simples. Pode ser alterada antes de publicar.

## ADR-012 — Motores da 0.2.0: DeepL Free e LibreTranslate; MyMemory descartado (2026-12-21)
**Contexto.** Era preciso um 2º/3º motor gratuito, sem cartão, com fallback real. Documentação consultada em
2026-12-21: DeepL (POST com JSON e cabeçalho `Authorization: DeepL-Auth-Key`, plano Free em `api-free.deepl.com`,
`auth_key` na URL e GET foram descontinuados), LibreTranslate (`POST /translate` com JSON; chave opcional em
instância própria) e MyMemory (GET com `q` na URL; limite anônimo ~5 mil caracteres/dia; limite de ~500 bytes por
requisição, não confirmado na página oficial de limites).
**Decisão.** Implementar DeepL Free (chave via DPAPI; o texto vai no corpo, nunca na URL) e LibreTranslate com URL
configurável. Descartar MyMemory: o texto iria na URL (fica em logs de servidores/proxies), o limite por requisição
é pequeno e a qualidade, irregular. Motores que exigem configuração implementam `IsConfigured` e são ignorados pelo
fallback até serem configurados.
**Privacidade.** O consentimento é por motor. Para o LibreTranslate, trocar a URL revoga o consentimento (o destino
mudou); instâncias em loopback (`localhost`) não saem do computador e não pedem consentimento.
**Consequências.** Sem chave/instância reais, DeepL e LibreTranslate foram verificados só com HTTP simulado (StubHandler);
validar com uma chave real é um passo manual. Com chave `:fx` o endpoint Free é usado sempre; chaves Pro não são suportadas.

## ADR-013 — Comandos de shell em texto corrido: heurística conservadora (2026-12-21)
**Contexto.** Comandos escritos sem crases (`rode sudo apt install nginx -y`) seriam traduzidos pelo motor.
**Decisão.** `CommandDetector` (Core) marca como protegido (`ProtectedKind.Command`) o trecho que começa numa palavra
de comando conhecida **e** é seguido de algo com cara de argumento (opção `-x/--x/+x`, caminho, variável, URL, aspas,
pipe, subcomando conhecido ou, em cmdlets PowerShell `Verbo-Substantivo`, valores em PascalCase). Palavras que também
existem na prosa ("cat", "find", "top", "set", "cargo"...) exigem opção/caminho logo depois. Linhas com prompt
(`$ `, `PS C:\>`) são comando inteiro. O trecho termina em pontuação de frase, palavra de parada (e, ou, depois, para...)
ou fim da linha. Código entre crases continua sendo tratado como código.
**Consequências.** Falsos negativos são possíveis (comando raro → traduzido); preferimos isso a corromper prosa.
A proteção mantém o contrato de validação dos marcadores e o fallback por segmentos (ADR-005).

## ADR-014 — Mensagens recebidas: janela sem foco, leitura só por atalho (2026-12-21)
**Decisão.** `IncomingTranslationWorkflow` lê a seleção (Ctrl+C) quando o usuário aciona o atalho; sem seleção usa o texto
já copiado. Restaura a área de transferência, nunca escreve no aplicativo de origem e obedece à lista de aplicativos,
ao consentimento e ao limite de tamanho. A janela (`TranslationWindow`) usa `WS_EX_NOACTIVATE`/`WS_EX_TOOLWINDOW`,
fica no canto inferior direito e só o botão "Copiar" grava na área de transferência (ação explícita do usuário).
O conteúdo da mensagem não é registrado em log.

## ADR-015 — Offline: Ollama como motor; Argos via LibreTranslate local (2026-12-21)
**Contexto.** A 0.3.0 pede tradução offline. Argos Translate é uma biblioteca Python (pacotes de idioma de ~100 MB,
atividade incerta); Ollama expõe uma API HTTP local simples; a máquina tem GTX 1650 de 4 GB.
**Decisão.** Implementar `OllamaEngine` (`/api/chat`, `stream=false`, `temperature=0`, prompt de sistema que manda
apenas traduzir, copiar os `[[QTn]]` e ignorar instruções contidas no texto). Loopback = local (sem consentimento).
Argos não vira motor próprio: quem quiser usá-lo roda um LibreTranslate local e aponta o motor LibreTranslate para ele.
**Consequências.** Não requer Python no app. Modelos pequenos podem errar marcadores; o `TranslationService` valida e
cai para tradução por segmentos (ADR-005). Sem Ollama na máquina, só há testes com HTTP simulado.

## ADR-016 — Glossário com tradução fixa por substituição de marcador (2026-12-21)
**Decisão.** Entradas `Term → Translation` entram no `ContentProtector` como trechos protegidos
(`ProtectedKind.GlossaryTranslation`, prioridade acima de arquivos e abaixo de código/URL/comandos) e são **restauradas
com a tradução fixa** em vez do original. Assim o motor nunca vê o termo, a substituição vale na tradução por segmentos
e o texto só com o termo é resolvido sem chamar motor. Caixa: ALL CAPS → maiúsculas; inicial maiúscula → inicial maiúscula.
**Limitações.** Sem flexão (plural/gênero) — cadastre as formas necessárias. A entrada vale nas duas direções (casa o texto literal).

## ADR-017 — Perfis por aplicativo e detecção de idioma (2026-12-21)
**Decisão.** `AppProfile` (processo, origem, destino, destino das recebidas, motor preferido) é resolvido por
`AppSettings.ProfileFor`; campos nulos herdam o global. Atalhos **não** são por perfil (`RegisterHotKey` é global).
Detecção: se a origem é "auto" e o idioma detectado (ignorando região) é o de destino, o fluxo retorna
`AlreadyInTarget` sem alterar o campo de mensagem; o aviso só existe quando o motor informa o idioma detectado.

## ADR-018 — Instalador próprio por usuário em vez de MSIX/Inno Setup (2026-12-21)
**Contexto.** Requisito: instalar sem administrador e sem custo. Ferramentas disponíveis na máquina: .NET SDK e IExpress
(obsoleto). Inno Setup/WiX não estão instalados; MSIX exige assinatura confiável (certificado) para instalar fora da Store.
**Decisão.** `QuickTranslate.Setup`: um `Setup.exe` WPF de arquivo único com o `payload.zip` embutido (gerado por
`dotnet publish ... -p:BuildPayload=true`). A lógica (`InstallEngine`, no Core) é separada do Windows por `IInstallEnvironment`
e testada com fakes (extração segura, troca com reversão, desinstalação). O `Setup.exe` é copiado para a pasta de instalação
e serve de desinstalador (`UninstallString` em HKCU). Tudo em HKCU/pastas do usuário.
**Consequências.** Sem dependência externa nem administrador. Sem assinatura → aviso do SmartScreen. Requer o runtime
.NET 10 Desktop (o app é *framework-dependent* para ficar pequeno, ~0,6 MB); o Setup não instala o runtime — se faltar, o Windows oferece o download ao abrir o app.

## ADR-019 — Atualizações por manifesto, só ao clicar (2026-12-21)
**Decisão.** O app não consulta nada sozinho. Em Sobre → Atualizações, o usuário informa a URL HTTPS de um manifesto
`{ "version", "url", "sha256", "size?", "notes?" }`; o app compara versões semânticas, baixa o instalador (limite de 400 MB, nome
de arquivo fixo, `.part` apagado em falha) e confere o SHA-256. Nunca executa o instalador: o usuário clica em "Abrir instalador".
HTTP só é aceito em loopback (testes). Nenhum dado do usuário é enviado (um `GET`, sem identificadores além do que o HTTP exige).
**Limitação.** O hash vem do mesmo canal do manifesto: protege contra corrupção e troca do arquivo, não contra o comprometimento
do servidor do manifesto. Assinatura de manifesto/código fica no ROADMAP.

## ADR-020 — Desempenho: reduzir memória em repouso; sem trimming (2026-12-21)
**Medições (Release, esta máquina).** Inicialização até a janela: ~700 ms; até "iniciado" (modo bandeja): ~560 ms (≈ 390 ms só
até as configurações, por causa de runtime/WPF; ≈ 150 ms de hotkeys). ReadyToRun: ganho desprezível (≈ 555 vs ≈ 565 ms), mantido
no `publish` por ser gratuito. `TieredPGO=0`, `TieredCompilation=0` não ajudaram. Memória na bandeja: conjunto de trabalho 108 MB
(privada 51 MB).
**Decisão.** `MemoryTrimmer`: ao esconder a janela ou terminar uma tradução, coleta o lixo (GC compactante) e chama
`EmptyWorkingSet` após 4 s de repouso → conjunto de trabalho de ~5–7 MB (as páginas voltam sob demanda). Memória privada
confirmada permanece ~53 MB (é o runtime/WPF). Sem *trimming* de assemblies: WPF e `CommunityToolkit.Mvvm` usam reflexão/XAML e o
ganho não compensa o risco.

## ADR-021 — Releases e servidor de atualização no GitHub (2026-12-21)
**Decisão.** O repositório é público (`kenfabioh/quicktranslate`) e uma tag `vX.Y.Z` dispara `.github/workflows/release.yml`: compila,
roda os testes (sem `Integration`, que exigem sessão interativa), gera `QuickTranslate-Setup-X.Y.Z.exe`, `update.json` (versão, URL, SHA-256, tamanho)
e as notas (seção do CHANGELOG + hash) e publica a release (pré-lançamento se a versão tiver sufixo). A versão vem da tag (reescreve
`Directory.Build.props` só no runner). O app lê `https://github.com/kenfabioh/quicktranslate/releases/latest/download/update.json`
(o `latest` ignora pré-lançamentos). `ci.yml` compila e testa a cada push/PR.
**Limites.** Repositório privado não serve como fonte (404 sem autenticação). O hash vem da mesma release: integridade, não autoria
(ADR-019). Quem controlar o repositório controla as atualizações: proteja a conta (2FA) e a branch `main`.
**Padrão (adendo).** `UpdateSettings.DefaultFeedUrl` aponta para o manifesto do repositório oficial; o esquema de configurações passou para 2 e a migração
1 → 2 preenche o endereço só quando estava vazio (quem apagou de propósito na versão 2 continua desativado). Continua sem nenhuma consulta de rede antes do clique.
