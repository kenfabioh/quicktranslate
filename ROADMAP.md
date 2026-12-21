# Roadmap

Legenda: ✅ feito · 🚧 parcial · ⏳ planejado

## v0.1.0 — Fundação ✅
- ✅ Estrutura, interface, primeiro motor gratuito, pt→en, atalho global, substituição no Discord
- ✅ Configurações persistentes, bandeja, testes automatizados
- ⚠️ **Depende de validação manual no Discord real** (veja [docs/TESTING.md](docs/TESTING.md#validação-manual-pendente))

Adiantado da 0.2.0: proteção de conteúdo (URLs, menções, emojis, código, caminhos, IPs, arquivos, glossário simples)
e infraestrutura de fallback entre motores (testada com motores falsos; só há um motor real).

## v0.2.0 — Vários motores e mensagens recebidas ✅ (falta validação manual no Discord)
- ✅ DeepL API Free e LibreTranslate (instância própria) + UI de chave de API (DPAPI)
- ✅ Fallback automático com mais de um motor real
- ✅ Tradução de mensagens recebidas: atalho `Ctrl+Alt+R` lê a seleção/área de transferência e traduz para o português
- ✅ Janela flutuante (sem roubar foco) com botão de copiar
- ✅ Preservação de comandos Linux/PowerShell em texto corrido (heurística; veja ADR-013)
- ⚠️ DeepL/LibreTranslate foram testados só com HTTP simulado (sem chave/instância reais); a janela flutuante e o
  atalho foram validados ponta a ponta em alvo controlado, não no Discord real (docs/TESTING.md)

## v0.3.0 — Offline, glossário e perfis ✅ (falta validação manual)
- ✅ Tradução offline: motor Ollama (modelos locais ≤ 4B); Argos via LibreTranslate local (ADR-015)
- ✅ Glossário com tradução personalizada por termo
- ✅ Perfis por aplicativo (idiomas e motor preferido; atalhos continuam globais, pois `RegisterHotKey` não é por processo)
- ✅ Detecção automática de idioma de ponta a ponta (aviso quando o texto já está no idioma de destino)
- ⚠️ O Ollama não está instalado nesta máquina: o motor foi testado só com HTTP simulado. Falta avaliar qualidade/velocidade
  de modelos reais (gemma3:4b, Phi-4 Mini) em pt↔en com a GTX 1650 e a fidelidade aos marcadores `[[QTn]]`.

## v0.4.0 — Distribuição ✅ (falta validação manual do Setup.exe com interface)
- ✅ Instalador por usuário (`Setup.exe` próprio; sem administrador) — ADR-018
- ✅ Atualizações: manifesto HTTPS + download com SHA-256, sem execução automática — ADR-019
- ✅ Desempenho: memória em repouso ~108 MB → ~5–7 MB (conjunto de trabalho); ReadyToRun no `publish` — ADR-020
- ✅ Testes de integração da camada Windows (hotkey, clipboard, atalhos); `SendInput` real não é automatizado (veja docs/TESTING.md)
- ⚠️ Sem assinatura de código: o SmartScreen avisará ao executar o `Setup.exe` baixado. Assinar exige um certificado pago, fora do escopo gratuito.
- ⚠️ Não há servidor de atualizações: o recurso só funciona quando você (ou o mantenedor) publica o manifesto e informa a URL.

## Ideias futuras (sem versão)
- Assinatura do instalador (certificado), canal de atualização automática com assinatura de manifesto.
- Motor Microsoft Translator/Argos nativo, histórico opcional local criptografado, tradução de mensagens recebidas por seleção de região.

## Avaliação de motores (resumo; detalhes em docs/DECISIONS.md, ADR-004)
| Motor | Gratuito sem cartão? | Situação |
|---|---|---|
| Google (endpoint não oficial) | Sim, sem chave | **Implementado.** Sem termos/limites publicados; 429 intermitente observado |
| DeepL API Free | 500 mil car./mês | **Implementado (0.2.0)**; exige cadastro e chave (cartão: confirmar no cadastro) |
| LibreTranslate | Só instância própria | **Implementado (0.2.0)** com URL própria; instância pública exige chave paga; self-hosted (AGPLv3) gratuito |
| MyMemory | 5 mil car./dia anônimo | Descartado: só GET (texto na URL), ~500 bytes por requisição (ADR-012) |
| Microsoft Translator (Azure F0) | 2 mi car./mês | Exige conta Azure (cartão provável); endpoint do Edge é não oficial e foi descartado |
| Argos Translate | Sim, offline | Via LibreTranslate local (ADR-015); Python; licença MIT/CC0; manutenção incerta em 2026 |
| Ollama (local) | Sim | **Implementado (0.3.0)**; não instalado na máquina; 4 GB de VRAM → modelos ≤ 4B (ex.: gemma3:4b) |

## Problemas conhecidos
1. **Google não oficial pode limitar (HTTP 429) ou mudar sem aviso.** Mitigação: tentativas com espera;
   o fallback para DeepL/LibreTranslate existe desde a 0.2.0 (se configurados).
2. **Discord em modo administrador**: o Windows (UIPI) bloqueia teclas simuladas por um app sem privilégios.
   O app avisa quando `SendInput` falha; execute ambos no mesmo nível.
3. **Backup da área de transferência é "o melhor possível"**: formatos privados de renderização tardia
   (ex.: alguns dados de Office) podem não ser restaurados.
4. **Em terminais**, `Ctrl+C` interrompe processos; por isso o app só atua em aplicativos da lista permitida.
5. Se outro programa monitora/segura a área de transferência, a captura pode demorar até o limite configurado
   (padrão 700 ms) e falhar com "não há texto".
6. O tema Fluent nativo do WPF ainda é marcado como experimental no .NET 10 (`WPF0001` suprimido).
7. Atalhos `Ctrl+Alt+<letra>` equivalem a `AltGr+<letra>` em alguns teclados; o padrão `T` não produz caractere
   no ABNT2, mas conflitos são sinalizados na tela de Atalhos.
7. A barra de título nativa segue o tema do Windows, não o escolhido no app (ex.: app claro com Windows escuro).
8. A detecção de comandos em texto corrido é uma **heurística**: um comando raro ou escrito de forma incomum pode
   ser traduzido, e prosa que imita um comando pode ser preservada. Use crases/blocos de código para garantir.
9. A janela de tradução recebida aparece no canto inferior direito da área de trabalho principal e fica sobre
   outras janelas; aplicativos em tela cheia exclusiva podem escondê-la.
10. Modelos locais pequenos podem alterar/omitir os marcadores de proteção ou "obedecer" ao texto; a validação dos
    marcadores e a tradução por segmentos mitigam, mas a qualidade varia por modelo. Revise antes de enviar.
11. A detecção de idioma depende do motor (Google, DeepL e LibreTranslate informam; o Ollama não) — sem detecção, o
    aviso "já está no idioma de destino" não aparece.
12. Sem assinatura de código, o Windows SmartScreen pode exibir "aplicativo não reconhecido" no `Setup.exe`.
13. O hash SHA-256 do manifesto de atualização garante integridade, não autoria: use apenas um endereço em que você confie.
