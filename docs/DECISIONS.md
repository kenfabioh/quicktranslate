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
