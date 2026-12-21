# Testes

## Como executar
```powershell
dotnet test tests/QuickTranslate.Tests
```
Estado em v0.1.0: **129 testes, todos passando** (xUnit 2.9, `net10.0-windows`; sem bibliotecas de mock — apenas fakes em `Helpers/Fakes.cs`).

## O que é coberto automaticamente (Core)
| Área | Arquivo | O que verifica |
|---|---|---|
| Proteção de conteúdo | `ContentProtectorTests` | URLs, menções/emojis do Discord, código, IPs v4/v6, caminhos Windows/UNC/Unix, arquivos, emojis (ZWJ, bandeiras, keycap), glossário, Markdown, ida-e-volta, validação de marcadores perdidos/duplicados/inventados, colisão de prefixo, "nada a traduzir" |
| Motor Google | `GoogleTranslateEngineTests` | Parse da resposta, texto no corpo do POST (não na URL), espaços preservados, divisão de textos longos, 429/503 com retries e cancelamento, 403 sem retry, payload inesperado, falha de rede |
| Divisão de texto | `TextChunkerTests` | Reconstrução exata, limites, sem cortar emoji ao meio |
| Serviço | `TranslationServiceTests` | Restauração, fallback entre motores, ordem, consentimento, ausência de motor, segmentação, glossário, log sem conteúdo, cancelamento |
| Fluxo | `OutgoingWorkflowTests` | Substituição sem enviar, enviar com Enter, restauração do clipboard (inclusive em falha), app não permitido, troca de janela, campo vazio, limite de tamanho, modificadores presos, seleção vs. tudo, consentimento (pedir uma vez / negar), execução única, texto só com links/emojis |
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
