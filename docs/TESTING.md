# Testes

## Como executar
```powershell
dotnet test tests/QuickTranslate.Tests
```
Estado em v0.4.0: **270 testes, todos passando** (xUnit 2.9, `net10.0-windows`; sem bibliotecas de mock — apenas fakes em `Helpers/Fakes.cs`).

## O que é coberto automaticamente (Core)
| Área | Arquivo | O que verifica |
|---|---|---|
| Proteção de conteúdo | `ContentProtectorTests` | URLs, menções/emojis do Discord, código, IPs v4/v6, caminhos Windows/UNC/Unix, arquivos, emojis (ZWJ, bandeiras, keycap), glossário, Markdown, ida-e-volta, validação de marcadores perdidos/duplicados/inventados, colisão de prefixo, "nada a traduzir" |
| Motor Google | `GoogleTranslateEngineTests` | Parse da resposta, texto no corpo do POST (não na URL), espaços preservados, divisão de textos longos, 429/503 com retries e cancelamento, 403 sem retry, payload inesperado, falha de rede |
| Divisão de texto | `TextChunkerTests` | Reconstrução exata, limites, sem cortar emoji ao meio |
| Serviço | `TranslationServiceTests` | Restauração, fallback entre motores, ordem, consentimento, ausência de motor, segmentação, glossário, log sem conteúdo, cancelamento |
| Fluxo | `OutgoingWorkflowTests` | Substituição sem enviar, enviar com Enter, restauração do clipboard (inclusive em falha), app não permitido, troca de janela, campo vazio, limite de tamanho, modificadores presos, seleção vs. tudo, consentimento (pedir uma vez / negar), execução única, texto só com links/emojis |
| Comandos de shell | `CommandProtectionTests` | Linux/PowerShell em texto corrido, linhas com prompt, comando com URL, crases, vários comandos, e prosa comum que **não** deve ser protegida |
| Mensagens recebidas | `IncomingWorkflowTests` | Seleção vs. área de transferência, auto-detecção, não escreve no app, restaura clipboard, app não permitido, consentimento, limite de tamanho, conteúdo técnico preservado, log sem conteúdo |
| DeepL / LibreTranslate | `DeepLEngineTests`, `LibreTranslateEngineTests`, `ConfigurableEngineFallbackTests` | Requisições (POST/JSON, cabeçalho, texto fora da URL), mapeamento de idiomas, erros HTTP sem vazar texto, loopback = local, motor não configurado ignorado, fallback entre motores |
| Atualizações | `UpdateCheckerTests` | Sem URL = nenhuma requisição, só HTTPS, comparação semântica (0.10 > 0.9), manifestos inválidos, erros de rede, hash conferido, divergência apaga o arquivo, nome fixo (sem path traversal), progresso |
| Instalador (lógica) | `InstallEngineTests` | Instala, atalhos, entrada de desinstalação, atualização por cima, recusa app aberto, zip slip, pacote incompleto mantém a versão anterior, pastas perigosas, desinstalação (mantém/remove dados) |
| Integração Windows | `WindowsLayerIntegrationTests` | `RegisterHotKey` real (conflito, liberação, `WM_HOTKEY`), clipboard real (exclusão do histórico, backup/restauração, espera), atalho `.lnk` real |
| Glossário personalizado | `GlossaryTranslationTests` | Substituição após restaurar, caixa, palavras inteiras, termo mais longo vence, entradas adjacentes, código/URL intactos, tradução por segmentos, texto só com o termo, normalização |
| Perfis e detecção | `ProfileAndDetectionTests` | Perfil por app (idiomas e motor preferido), fluxo usa o perfil, auto-detect = destino não altera o texto, mensagem recebida já no idioma não abre janela, idiomas com região, ida-e-volta dos perfis |
| Ollama | `OllamaEngineTests` | Requisição `/api/chat` e prompt, auto-detect no prompt, loopback = local, sem modelo = não configurado, erros sem vazar texto, resposta vazia/inválida, marcadores perdidos → segmentos |
| Atalhos | `HotkeyGestureTests` | Parse/formatação, valores iguais aos do Win32 |
| Configurações/segredos | `SettingsAndSecretsTests` | Padrões, ida-e-volta, arquivo corrompido, normalização, DPAPI (sem texto puro no arquivo) |

## Validação ponta a ponta feita em 2026-12-10 (alvo controlado)
Alvo: janela própria de teste com `RichTextBox` (processo `powershell`, liberado só no ambiente de teste via
`QUICKTRANSLATE_DATA_DIR`), tradução real pelo Google, atalho disparado com `SendKeys ^%t`:
- ✅ Texto `Olá pessoal, veja https://example.com/teste e fale com <@123456789012345678> 😀 amanhã, o arquivo C:\Temp\log.txt está no servidor 192.168.0.10.`
  → `Hi everyone, see https://example.com/teste and talk to <@123456789012345678> 😀 tomorrow, the file C:\Temp\log.txt is on the server 192.168.0.10.`
- ✅ Área de transferência anterior (`ANTES-CLIPBOARD`) restaurada.
- ✅ Primeira vez: diálogo de consentimento; "Autorizar" traduz e devolve o foco à janela certa; "Não autorizar" não grava consentimento nem altera o texto.
- ✅ Log sem conteúdo de mensagens.
- ✅ Janela de configurações inspecionada (tema escuro automático, todas as seções); captura de telas via UI Automation.
- ⚠️ O Google respondeu HTTP 429 em uma execução; o retry educado foi adicionado depois e a repetição funcionou.

## Validação manual pendente
### Validada no Discord real em 21/12/2026 (feita pelo usuário, build Debug 0.1.0, Discord 1.0.9275)
- ✅ Item 1: `Ctrl+Alt+T` no Discord traduziu o rascunho pt→en (3 execuções com `Success`; 5 a 48 caracteres; captura em ~100–200 ms; tradução 0,1–2 s). O usuário confirmou o resultado no campo.
- ✅ Consentimento do Google pedido na 1ª vez e concedido; as execuções seguintes não perguntaram de novo.
- ✅ Item 5: atalho ignorado em outros aplicativos (`explorer`, `Notepad` → `AppNotAllowed`).
- O log (somente metadados) confirma que nenhum conteúdo de mensagem foi registrado.
- ⚠️ Os textos testados tinham `protegidos=0` no log: menções, links, emoji, código e Markdown **não** foram exercitados no Discord real (só no teste de ponta a ponta com janela própria). Itens 2–4 e 6–12 continuam sem validação manual.

### Restante do checklist
1. ~~Abrir o Discord e traduzir com `Ctrl+Alt+T`~~ (validado acima).
2. Mensagem com `@alguém`, `#canal`, emoji personalizado, link, bloco de código e `**negrito**` → tudo preservado.
3. Mensagem de várias linhas (Shift+Enter) → quebras preservadas.
4. Trocar de janela durante a tradução → aviso "janela ativa mudou" e nenhum texto colado.
5. ~~Em outro aplicativo (ex.: Bloco de Notas) → atalho ignorado com aviso.~~ (validado acima)
6. Ativar "traduzir e enviar" → a mensagem é enviada exatamente uma vez.
7. Discord executado como administrador → aviso de bloqueio do Windows (UIPI).
8. Ícone da bandeja: menu (Abrir/Sair), clique abre a janela; fechar a janela mantém na bandeja.
9. Inicialização com o Windows ligada/desligada (verificar `HKCU\...\Run`); segunda instância apenas abre a primeira.
10. Tema Claro/Escuro/Automático; mudar o tema do Windows com "Automático".
11. Atalho em uso por outro programa → aviso na tela de Atalhos.
12. Telas com DPI alto / múltiplos monitores (overlay aparece na área de trabalho principal).

## Lacunas conhecidas (planejadas para 0.4.0)
Testes automatizados da camada Windows (hotkey, clipboard, `SendInput`) e de UI; testes de integração contra motores reais (sujeitos a limites).

## Validação ponta a ponta feita em 2026-12-21 (v0.2.0, alvo controlado)
Alvo: janela própria com `RichTextBox` (processo `powershell`, liberado só via `QUICKTRANSLATE_DATA_DIR`), tradução real pelo Google.
- ✅ `Ctrl+Alt+R` com texto selecionado em inglês (`... run sudo apt install nginx -y and then check https://example.com/status ...`)
  → janela flutuante: `Olá a todos, executem sudo apt install nginx -y e verifiquem https://example.com/status antes da reunião de amanhã.`
  (comando e URL preservados; log: `protegidos=2`, sem conteúdo).
- ✅ O foco continuou na janela de origem; o botão "Copiar tradução" colocou o texto na área de transferência.
- ✅ Telas *Motores de tradução* (campos de chave/endereço) e *Atalhos* inspecionadas visualmente.
- ⚠️ Não validado: chave DeepL real, instância LibreTranslate real, `Ctrl+Alt+R` no Discord real, janela em múltiplos monitores/DPI.

### Pendente de validação manual (0.2.0)
1. No Discord, selecionar uma mensagem recebida e `Ctrl+Alt+R` → janela flutuante; "Copiar tradução".
2. Sem seleção, com texto copiado → traduz o conteúdo da área de transferência.
3. DeepL: salvar uma chave `:fx` real → "Testar motor"; remover a chave → motor volta a "não configurado".
4. LibreTranslate local (`http://localhost:5000`) → sem pedido de consentimento; trocar a URL → consentimento pedido de novo.
5. Fallback: Google bloqueado/offline + DeepL configurado → tradução sai pelo DeepL.

## Verificação da v0.3.0 (2026-12-21)
- ✅ Telas *Aplicativos* (perfis), *Glossário* (traduções personalizadas) e *Motores de tradução* (Ollama/LibreTranslate) inspecionadas visualmente; perfil e entrada carregados de um `settings.json` de teste.
- ⚠️ Não validado: Ollama real (não instalado), perfis e glossário no Discord real.

### Pendente de validação manual (0.3.0)
1. Instalar o Ollama + `ollama pull gemma3:4b`, informar o modelo em Motores de tradução → "Testar motor"; medir tempo e fidelidade aos marcadores com frases reais (links, menções, comandos).
2. Glossário: cadastrar `servidor → server` e traduzir "o servidor caiu" no Discord.
3. Perfil: criar perfil para `Discord` com destino "Espanhol" e confirmar a troca de idioma só nesse aplicativo.
4. Origem "Detectar automaticamente" + texto já em inglês (destino inglês) → aviso, campo intacto.
5. Mensagem recebida já em português → aviso "já está em Português", sem janela.

## Verificação da v0.4.0 (2026-12-21)
- ✅ 270 testes (47 novos), incluindo integração com o Windows real. Os testes de clipboard salvam e restauram o conteúdo; os de hotkey usam Ctrl+Alt+Shift+F24 e não enviam teclas.
- ✅ `Setup.exe` publicado (arquivo único, ~1 MB): instalação silenciosa em pasta de teste → arquivos, atalho no Menu Iniciar/área de trabalho (alvo correto), entrada em *Aplicativos instalados* (`UninstallString`), app instalado inicia; desinstalar com o app aberto é recusado (exit 1); desinstalação remove pasta, atalhos e registro e **preserva** as configurações.
- ✅ Janela do Setup abre e expõe os campos (verificado por UI Automation).
- ⚠️ Não validado: clicar nos botões do Setup (assistente com interface), a página Sobre → Atualizações com um manifesto real (não há servidor), SmartScreen com um `Setup.exe` baixado, execução em outra máquina/usuário.
- ⚠️ `SendInput` (Ctrl+C/V) continua validado só manualmente no Discord real (não é seguro automatizar em janelas do usuário).

### Como gerar e testar o instalador
```powershell
dotnet publish src/QuickTranslate.Setup -c Release -r win-x64 --self-contained false -p:BuildPayload=true -p:PublishSingleFile=true -o artifacts/setup
$env:QUICKTRANSLATE_DATA_DIR = "$env:TEMP\qt-dados"   # isola as configurações do teste
artifacts\setup\Setup.exe /silent /dir="$env:TEMP\qt-instalado" /desktop
artifacts\setup\Setup.exe /silent /uninstall   # (use o Setup.exe da pasta instalada)
```

### Pendente de validação manual (0.4.0)
1. Executar `Setup.exe` com interface (instalar, abrir ao concluir, desinstalar pelo *Aplicativos instalados*).
2. Publicar um `update.json` (HTTPS) de teste e usar Sobre → Atualizações (verificar, baixar, hash divergente).
3. Reiniciar o Windows com "iniciar com o Windows" ativo na instalação por usuário.

## Validações adicionais automatizadas (2026-12-21, pós-0.4.0)
- ✅ **Setup.exe com interface** (via UI Automation): campo de pasta, instalar → "Instalação concluída", arquivos e entrada em *Aplicativos instalados* (0.4.0), Concluir fecha; o `UninstallString` abre a tela de desinstalação → "QuickTranslate removido" e pasta, registro e atalho somem; configurações preservadas.
- ✅ **Sobre → Atualizações** contra um manifesto local (`http://127.0.0.1`, único HTTP aceito): 0.5.0 disponível → download conferido (`QuickTranslate-Setup-0.5.0.exe`); hash divergente → "arquivo descartado" e nada fica no disco; mesma versão → "já está na versão mais recente" (baixar desabilitado); 404 e URL `http://` externa → mensagens claras.
- ✅ **Glossário + perfil de ponta a ponta** (Ctrl+Alt+T real em janela-alvo própria, processo `powershell`, motor Google): "servidor" → "server" (sem perfil) e, com perfil de destino `es`, a frase sai em espanhol mantendo "server"; `sudo systemctl restart nginx` e a URL ficam intactos (`protegidos=3`); texto só com o termo é resolvido sem chamar o motor; o log só tem metadados.
- ⚠️ Observação de qualidade: com o termo do glossário substituído por marcador, o Google às vezes omite o artigo ("O servidor caiu" → "server fell yesterday."). É limitação do marcador com o motor não oficial; revise antes de enviar.
- ⚠️ Ainda manual: Discord real (Ctrl+Alt+R, glossário/perfil), Ollama real, DeepL/LibreTranslate reais, reinício do Windows com autostart, SmartScreen.

### Workflows do GitHub Actions
- `ci.yml` (push/PR): build + testes sem a pasta `Integration`. `release.yml` (tag `v*`): publica a release. Teste do empacotamento sem publicar: Actions → Release → *Run workflow* (gera o artefato `teste-release`).
- ✅ Endereço padrão de atualizações verificado com o `UpdateChecker` contra o GitHub real (sem login): app 0.4.0 → "já está na versão mais recente"; app 0.3.0 → "nova versão disponível: 0.4.0".
