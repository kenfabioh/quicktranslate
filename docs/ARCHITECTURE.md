# Arquitetura

## Visão geral
```
┌──────────────────────────── QuickTranslate.App (WPF, net10.0-windows) ───────────────────────────┐
│  Views/Pages  ←→  ViewModels (MVVM, CommunityToolkit.Mvvm)  →  SettingsService (debounce+save)   │
│  App.xaml.cs  = composition root manual (sem contêiner de DI)                                     │
│  Services/  GlobalHotkeyManager (RegisterHotKey)   WindowsKeyboardInput (SendInput)               │
│             WpfClipboardService   WindowsForegroundService   OverlayNotifier   ConsentPrompt      │
│             TrayIconService (NotifyIcon)   AutostartService (HKCU\Run)   ThemeService             │
└───────────────▲──────────────────────────────────────────────────────────────────────────────────┘
                │ implementa interfaces
┌───────────────┴────────────────── QuickTranslate.Core (net10.0, sem UI) ──────────────────────────┐
│  Workflow/   OutgoingTranslationWorkflow  +  IClipboardService / IKeyboardInput /                  │
│              IForegroundWindowService / IUserNotifier / IConsentPrompt                              │
│  Translation/ TranslationService (proteção + fallback + consentimento)                              │
│              ITranslationEngine ← GoogleTranslateEngine (… futuros motores)                         │
│  Protection/ ContentProtector → ProtectedContent (marcadores [[QTn]] + restauração)                 │
│  Settings/   AppSettings, SettingsStore (JSON atômico), LanguageCatalog                             │
│  Security/   ISecretStore, DpapiSecretStore                                                         │
│  Hotkeys/    HotkeyGesture (parse/format, VK)        Diagnostics/ ILog, FileLog (só metadados)      │
└────────────────────────────────────────────────────────────────────────────────────────────────────┘
```
Princípio: **toda a lógica de decisão fica no Core e é testável com fakes**; o App contém apenas "cola" com o Windows.

## Fluxo "traduzir o que escrevo" (`OutgoingTranslationWorkflow`)
1. `WM_HOTKEY` chega à janela de mensagens (`GlobalHotkeyManager`) → `App.OnHotkeyAsync`.
2. Ignora se a janela ativa é o próprio QuickTranslate; `Busy` se já há uma tradução em andamento (semáforo).
3. Janela ativa precisa estar na lista de aplicativos (se a restrição estiver ligada) — **antes de enviar qualquer tecla**.
4. Espera o usuário soltar Ctrl/Alt/Shift/Win (até 2 s), senão aborta.
5. Faz backup da área de transferência.
6. Coloca uma *sentinela* na área de transferência; envia `Ctrl+A` e `Ctrl+C` (ou só `Ctrl+C` primeiro, se
   "apenas seleção" estiver ligado); espera o texto mudar (relógio real, padrão 700 ms).
7. `TranslationService.TranslateAsync`: protege conteúdo → escolhe motores habilitados **com consentimento** →
   traduz → restaura; falha de um motor passa ao próximo. Sem consentimento: o workflow pergunta ao usuário.
8. Confere que a janela ativa ainda é a original; coloca a tradução na área de transferência (excluída do
   histórico) e envia `Ctrl+V`; espera `PasteDelayMs`.
9. "Traduzir e enviar": reconfere a janela e envia `Enter`.
10. `finally`: restaura a área de transferência (se configurado) e notifica o resultado (overlay sem foco).

## Proteção de conteúdo
`ContentProtector.Protect` coleta trechos por regex com **prioridade** (código > URL > Discord > e-mail > caminho
Windows > IP > caminho Unix > arquivo > glossário > emoji > marcador Markdown), resolve sobreposições, funde
trechos adjacentes e substitui por `[[QTn]]` (o prefixo muda se o texto do usuário já contém `[[QT`).
`ProtectedContent.Restore` valida que **todos os marcadores voltaram exatamente uma vez**; marcadores de
abertura/fechamento de Markdown têm espaços inseridos pelo motor removidos. Se a validação falhar, o serviço
traduz apenas os trechos livres, um a um ("tradução por segmentos", limite de 24 requisições).
Texto sem letras fora de trechos protegidos não é enviado a nenhum motor.

## Threads
- UI thread (STA): WPF, `WM_HOTKEY`, **toda** operação de área de transferência (`WpfClipboardService` usa
  `Dispatcher.InvokeAsync`), overlay e diálogo de consentimento.
- O workflow usa `ConfigureAwait(false)`: continua em threads do pool; por isso os serviços Windows fazem a
  própria marshalização. `SendInput`/`GetAsyncKeyState` não têm afinidade de thread.

## Persistência e segurança
- `settings.json` (escrita atômica `.tmp` → `File.Replace`; arquivo inválido é copiado para `.corrompido` e
  substituído por padrões). `Normalize()` corrige valores fora dos limites.
- `secrets.dat`: valores DPAPI (`CurrentUser`, com entropia) em base64. Ainda sem uso em 0.1.0 (nenhum motor exige chave).
- Log: `FileLog` com rotação (1 MB). `SwitchableLog` respeita a opção de privacidade. Só metadados.

## Extensão: adicionar um motor
1. Implementar `ITranslationEngine` (`Id` estável, `RequiresExternalService`, `PrivacyNote` em pt-BR).
2. Lançar `TranslationException` (sem texto do usuário na mensagem; `isTransient` quando aplicável).
3. Registrar em `App.Compose` (`new TranslationService(new ITranslationEngine[] { ... })`).
4. A UI de Motores/Privacidade lista o novo motor automaticamente; chaves vão para `ISecretStore`.
5. Testes com `StubHandler` (HTTP) e/ou `FakeEngine`.

## Distribuição (v0.4.0)
- `src/QuickTranslate.Setup` (net10.0-windows, WPF): `Setup.exe` único; o pacote do app (`payload.zip`) é embutido no build com
  `-p:BuildPayload=true`. A lógica é `Core/Installation/InstallEngine` (extração segura, troca com reversão, desinstalação) sobre
  `IInstallEnvironment`; a implementação Windows (`WindowsInstallEnvironment`: atalhos via WScript.Shell, HKCU) fica no Setup.
- `Core/Updates/UpdateChecker`: manifesto JSON HTTPS → comparação de versões → download com SHA-256. Só por clique em Sobre.
- `App/Services/MemoryTrimmer`: GC + `EmptyWorkingSet` quando o app está em repouso na bandeja.
