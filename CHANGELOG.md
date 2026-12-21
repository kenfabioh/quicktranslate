# Changelog

Formato baseado em [Keep a Changelog](https://keepachangelog.com/pt-BR/1.1.0/) e versionamento
[SemVer](https://semver.org/lang/pt-BR/).

## [Não lançado]

### Alterado
- O endereço do manifesto de atualizações vem preenchido com o do repositório oficial (apague o campo para desativar); esquema de configurações 2 com migração. Ainda sem consulta de rede antes do clique. 3 novos testes (273).
- Botões de ordem dos motores não ficam mais cortados.

## [0.4.0] — 2026-12-21

Distribuição: instalador por usuário, verificação de atualizações com hash, memória em repouso e testes de integração.

### Adicionado
- **Instalador `Setup.exe`** (projeto `QuickTranslate.Setup`, arquivo único com o pacote embutido): instalação **por usuário, sem
  administrador**, em `%LOCALAPPDATA%\Programs\QuickTranslate`. Cria atalho no Menu Iniciar (e na área de trabalho, opcional)
  e a entrada em *Aplicativos instalados*; atualiza por cima de uma versão existente com reversão em caso de falha;
  recusa pastas perigosas (raiz do disco, Windows, perfil) e pacotes com caminhos maliciosos (zip slip); não instala com o
  app aberto. Desinstalação pelo próprio `Setup.exe /uninstall` (mantém suas configurações, a menos que você marque remover).
  Modo silencioso: `/silent`, `/dir=<pasta>`, `/desktop`, `/uninstall`, `/removedata`.
- **Atualizações** (Sobre → Atualizações): opcional, só ao clicar. Baixa um manifesto JSON (HTTPS) com versão, URL e SHA-256,
  compara versões, baixa o instalador e confere o hash (arquivo descartado se não bater). Nunca executa nada sozinho.
  Endereço vazio por padrão: sem endereço, nada é consultado.
- **Memória em repouso**: quando o app fica na bandeja, o conjunto de trabalho cai de ~108 MB para ~5–7 MB (`MemoryTrimmer`,
  executado alguns segundos depois de esconder a janela ou de uma tradução).
- Testes de integração da camada Windows (`tests/.../Integration`): `RegisterHotKey` real (registro, conflito, liberação,
  `WM_HOTKEY`), área de transferência real (texto, exclusão do histórico, backup/restauração, espera), criação de atalho `.lnk`.
- 47 novos testes (270 no total).

### Alterado
- `dotnet publish -r win-x64` gera binários ReadyToRun.

### Não implementado (decisão registrada)
- Instalador MSIX/Inno Setup/WiX, assinatura de código e *trimming* — veja ADR-018 a ADR-020.

## [0.3.0] — 2026-12-21

Offline, glossário com traduções fixas, perfis por aplicativo e detecção de idioma.

### Adicionado
- Motor **Ollama** (modelo local; `POST /api/chat`, `temperature=0`): offline e gratuito, o texto não sai do computador
  quando o Ollama está em `localhost`. Endereço e modelo configuráveis em Motores de tradução (padrão
  `http://localhost:11434`; modelos ≤ 4B, ex.: `gemma3:4b`, cabem em 4 GB de VRAM). Tempo limite mínimo de 90 s para
  o carregamento do modelo. Trocar o endereço revoga o consentimento.
- **Glossário com tradução personalizada**: "servidor" → "server" (palavras inteiras, sem diferenciar caixa; a caixa
  da tradução acompanha a do original). Aplicado também na tradução por segmentos e quando o texto só contém o termo.
- **Perfis por aplicativo** (Aplicativos): idioma de origem/destino, idioma das mensagens recebidas e motor preferido
  por processo; "Padrão" herda a configuração global. O motor preferido é tentado primeiro e os demais continuam como fallback.
- **Detecção automática de idioma ponta a ponta**: com origem "Detectar automaticamente", se o texto já estiver no
  idioma de destino nada é alterado e você é avisado (`AlreadyInTarget`); nas mensagens recebidas, a janela não abre
  quando a mensagem já está no seu idioma.
- 32 novos testes (223 no total).

### Alterado
- `TranslateOptions` ganhou `GlossaryEntries`; `OutgoingTranslationWorkflow.BuildOptions` aceita o nome do processo.
- Textos da tela Idiomas atualizados (a tradução de mensagens recebidas existe desde a 0.2.0).

### Não implementado (decisão registrada)
- **Argos Translate** como motor próprio: é uma biblioteca Python (dependência pesada e manutenção incerta). Para usá-lo
  offline, rode um LibreTranslate local (que usa o Argos) e aponte o motor LibreTranslate para `http://localhost:5000`.
  Veja ADR-015.

## [0.2.0] — 2026-12-21

Vários motores, tradução de mensagens recebidas e preservação de comandos de shell.

### Adicionado
- **Traduzir mensagem recebida** (`Ctrl+Alt+R`, ativável/desativável em Atalhos): lê a seleção atual (ou, sem
  seleção, o texto que você já copiou), traduz para o idioma configurado (origem detectada automaticamente) e mostra
  o resultado em uma **janela flutuante que não rouba o foco**, com botão **Copiar tradução**. Nada é escrito nem
  enviado no aplicativo de origem; a área de transferência é restaurada. Respeita a lista de aplicativos, o
  consentimento por motor e o limite de tamanho.
- Motor **DeepL API Free** (oficial, 500 mil caracteres/mês; exige chave gratuita).
- Motor **LibreTranslate** em instância própria (URL configurável; chave opcional). Instância em `localhost` é
  tratada como local (o texto não sai do computador e não pede consentimento).
- **Chaves de API** em Motores de tradução, guardadas com DPAPI (`secrets.dat`), nunca em `settings.json`; o campo
  é limpo depois de salvar. Trocar o endereço do LibreTranslate **revoga** a autorização de envio dada ao servidor anterior.
- Motores que precisam de configuração (`IsConfigured`) são ignorados pelo fallback até serem configurados, com
  mensagem clara quando são os únicos habilitados.
- **Fallback automático** entre motores reais (Google → DeepL → LibreTranslate, na ordem escolhida).
- Preservação de **comandos Linux/macOS e PowerShell/cmd em texto corrido** (ex.: `sudo apt install nginx -y`,
  `Get-ChildItem -Path C:\Temp -Recurse`, `$ ls -la | grep log`), com heurística conservadora para não tocar em
  prosa ("o cat dorme", "quero ver o top 10").
- Novos testes (191 no total).

### Alterado
- `IClipboardService` ganhou `GetTextAsync` (só chamado por ação explícita do usuário).
- `ITranslationEngine` ganhou `IsConfigured` e `ConfigurationHint` (implementação padrão).

### Não implementado (decisão registrada)
- **MyMemory** foi avaliado e descartado como motor padrão: só aceita GET (o texto iria na URL), limite de ~500
  bytes por requisição e 5 mil caracteres/dia anônimos. Veja ADR-012.
- **Microsoft Translator**: exige conta Azure (cartão provável); fora do requisito "sem cartão".

## [0.1.0] — 2026-12-10

Primeira versão funcional: traduzir o que se escreve (pt → en) no Discord com um atalho global.

### Adicionado
- Solução .NET 10 (`QuickTranslate.Core`, `QuickTranslate.App` WPF, `QuickTranslate.Tests`).
- Atalho global configurável (padrão `Ctrl+Alt+T`) que copia o campo de mensagem, traduz e **substitui** o texto
  pela tradução, sem enviar. Atalho opcional "traduzir e enviar" (`Ctrl+Alt+Enter`), **desativado por padrão**.
- Motor **Google Tradutor (não oficial)**, gratuito e sem chave, com tentativas educadas (espera crescente) em
  HTTP 429/503 e tempo limite configurável. Arquitetura modular (`ITranslationEngine`) com fallback automático
  entre motores habilitados.
- Preservação de conteúdo: URLs, e-mails, menções/canais/cargos/emojis personalizados/timestamps do Discord,
  `@everyone`/`@here`, `:atalhos:`, blocos e trechos de código, caminhos Windows/UNC/Unix, IPs (v4/v6),
  nomes de arquivo, emojis Unicode, marcadores Markdown e termos do glossário. Validação dos marcadores e
  tradução por segmentos como alternativa quando o motor os altera.
- Consentimento explícito, por motor, antes de enviar texto a serviços externos (diálogo na primeira vez;
  revogável em Privacidade).
- Segurança do fluxo: restrição a aplicativos permitidos (padrão: Discord), verificação de que a janela original
  continua ativa antes de colar/enviar, espera da liberação das teclas do atalho, limite de tamanho do texto.
- Área de transferência: backup e restauração dos formatos mais comuns; o texto temporário é marcado para não
  entrar no histórico (Win+V) nem na nuvem.
- Interface WPF (MVVM) com tema Fluent nativo claro/escuro/automático e as seções Geral, Idiomas, Motores de
  tradução, Atalhos, Aplicativos, Glossário, Privacidade, Configurações avançadas e Sobre.
- Ícone na bandeja, inicialização opcional com o Windows (HKCU), minimizar/fechar para a bandeja, instância única.
- Configurações em JSON (`%APPDATA%\QuickTranslate\settings.json`, escrita atômica, recuperação de arquivo
  corrompido), segredos protegidos com DPAPI, log local só com metadados.
- `QUICKTRANSLATE_DATA_DIR` para redirecionar a pasta de dados (modo portátil e testes).
- 129 testes automatizados (xUnit).

### Limitações conhecidas
Veja [ROADMAP.md](ROADMAP.md#problemas-conhecidos).
