# Guia do código

Este documento descreve o que cada parte do código faz e por que foi feita assim. O código
não leva comentários soltos no corpo dos métodos: tipos e funções públicas têm um resumo curto
em `///`, e as justificativas ficam aqui. As regras de negócio (RFxx, RNxx, CA-xx) estão nas
[specs](specs/README.md); este guia aponta para elas sem repeti-las.

## Arquitetura: MVC sobre camadas

```
            ┌──────────────────────── Jornal.Web (ASP.NET Core MVC) ───────────────────────┐
 navegador ─▶  Controllers  ──▶  ViewModels  ──▶  Views (.cshtml)                          │
            └──────┬────────────────────────────────────────────────────────────────────────┘
                   │ chama serviços (interfaces do Core)
            ┌──────▼──────── Model ───────────────────────────────────────────────────────┐
            │ Jornal.Core            domínio, regras puras, interfaces (sem I/O)          │
            │ Jornal.Infrastructure  EF Core + pgvector, Ollama, feeds, implementações     │
            └──────▲──────────────────────────────────────────────────────────────────────┘
                   │ mesmos serviços
            Jornal.Cli (comandos de terminal: seed, coletar, pauta, calibrar…)
```

- **Model** são os dois projetos de baixo. `Core` guarda as entidades e as regras que podem ser
  testadas sem banco (`RegrasPerfil`, `MontadorDePauta`, `Relacionados`…). `Infrastructure`
  implementa as interfaces do `Core` com banco, HTTP e IA.
- **Controller** recebe a requisição, chama um serviço do Model e escolhe a View. Não tem regra
  de negócio: se a regra vale também para o CLI, ela está no Model.
- **View** só exibe o ViewModel. **ViewModel** é o formato da tela, separado das entidades,
  para que o banco não vaze para o HTML e vice-versa.
- `Cli` é outra interface sobre o mesmo Model.

Regra de dependência: `Core` não referencia ninguém; `Infrastructure` referencia `Core`; `Web` e
`Cli` referenciam os dois e só fazem composição (injeção de dependência) e apresentação.

## Jornal.Core

### Comum

| Tipo | Função |
|---|---|
| `JornalOptions` | Seção `Jornal` do appsettings. Todos os limiares da spec 00. |
| `RegraNegocioException` | Erro de regra com o ID (`RN07`). UI e testes afirmam sobre o ID, não sobre a mensagem. |
| `Vetores.SimilaridadeCosseno` | Cosseno entre dois embeddings, a mesma métrica do índice HNSW (`vector_cosine_ops`). Mede direção, não comprimento. |
| `Vetores.Centroide` | Média dos vetores de um assunto. Representa o assunto no agrupamento e na busca de relacionados. |
| `ModeloDePrompt.Ler` | Lê um `prompts/*.md`: cabeçalho `id`/`versao` e as seções `## Sistema` e `## Usuário`. |
| `ModeloDePrompt.Renderizar` | Subconjunto de Mustache: `{{nome}}` e listas `{{#lista}}…{{/lista}}`. Escrito à mão porque só isso é necessário. |

### Coleta

| Tipo | Função e decisões |
|---|---|
| `NormalizadorItem.TextoPuro` | Tira HTML e decodifica entidades. Faz duas passadas de decodificação (há feeds com `&amp;nbsp;`) e limpa a marcação de novo depois de decodificar, porque `&amp;lt;script&amp;gt;` viraria tag. Duas passadas cobrem o caso real sem risco de laço. |
| `NormalizadorItem.Resumo` | Corta em 600 caracteres (RN02). Corta no último fim de frase, desde que ele esteja depois de 60% do limite; antes disso, corta por palavra, que preserva mais informação. |
| `NormalizadorItem.CanonicalizarLink` | Host em minúsculas (o caminho distingue maiúsculas e fica como veio), sem fragmento, sem porta padrão, sem barra final sozinha, sem `utm_*`, com os parâmetros em ordem alfabética. Assim a mesma notícia gera um hash só. |
| `DivisorDeTrechos.Dividir` | Quase todo item vira um trecho só (título + resumo). Textos longos viram janelas com uma frase de sobreposição, para o contexto não quebrar na fronteira; o título não é repetido no primeiro trecho. Ponto só fecha frase se vier seguido de espaço, por causa de "Dr." e "R$ 1.500". |
| `Trecho` | Copia `publicado_em`, `categoria_id` e `fonte` do item para filtrar a busca vetorial sem join (RF14). |

### Perfis (spec 03)

| Tipo | Função e decisões |
|---|---|
| `TipoTema` | `Especifico`, `Auxiliar` e `Geral`. **Geral** é o "subtema livre" do passo 4 da spec 03: área ampla que veio do texto livre e não coincide com uma categoria. Reforça a seção da sua categoria e nunca vira manchete. |
| `RegrasPerfil.ValidarCategorias` | RN07: exatamente 4 categorias distintas. Fica no Core para valer igual na tela, no serviço e no teste. O banco não consegue checar contagem de linhas. |
| `RegrasPerfil.PrioridadeInicial` | Tabela do RF04: específico 5, categoria e geral 3, auxiliar 1. |
| `RegrasPerfil.TextoParaEmbedding` | O próprio texto do tema, sem a categoria. A calibração mostrou que o sufixo "(categoria)" puxa o vetor para o assunto genérico da categoria e piora os acertos (ver `calibracao.md`, medição 2). |
| `RegrasPerfil.Normalizar` | Minúsculas, sem acento e sem pontuação: base para comparar temas e categorias. |
| `InterpretadorTemasExtraidos.TentarLer` | Lê o JSON do LLM, inclusive embrulhado em bloco ```` ```json ````. Slug fora das 4 categorias vira `null` (o tema continua valendo). Devolve `null` para quem chama tentar de novo. |
| `InterpretadorTemasExtraidos.AplicarRegras` | Descarta tema geral igual a uma categoria escolhida e tema repetido. |
| `InterpretadorTemasExtraidos.Fallback` | Na segunda falha do LLM, cada frase vira um tema específico candidato. O ponto só separa frase quando seguido de espaço, para ".NET" não virar dois temas. |
| `SeletorDeSugestoes.Selecionar` | Passo 5 (RF10). Busca em memória, porque o catálogo tem algumas dezenas de itens. Exclui as categorias escolhidas **e os subtemas delas**: a categoria escolhida já cobre os próprios subtemas, e sugeri-los seria redundante. |
| `IPerfilService` | Contrato do onboarding: listar categorias (com RN08), extrair temas, sugerir auxiliares, salvar e obter. |

### Recuperação (spec 05)

| Tipo | Função e decisões |
|---|---|
| `PautaDaEdicao`, `Assunto`, `TrechoRecuperado` | Saída da recuperação. `Assunto.Centroide` é o vetor de consulta dos relacionados; `DeTemaEspecifico` diz quem tem direito a eles. |
| `ParametrosDaPauta.LimiarPara` | Limiar por origem do tema: categoria e tema geral usam `LimiarSimilaridadeCategoria` (0,45), porque a busca já filtra pelos feeds da categoria; específico e auxiliar usam `LimiarSimilaridade` (0,50). |
| `MontadorDePauta.LimiteDaSecao` | A prioridade da categoria governa o espaço da seção (1 ou 2 → 1 assunto, 3 → 2, 4 ou 5 → 3), não só a ordem. Sem isso, "menos futebol" não mudaria nada visível na edição seguinte. |
| `MontadorDePauta.Montar` | Passos 1 a 3, puro: limiar, agrupamento e seleção. Recebe o que a busca vetorial devolveu e não toca em banco nem LLM, por isso todos os CA-05 de seleção são testes unitários. |
| — passo 1 | Um tema pode ter várias buscas (uma por subtema); os candidatos são juntados por tema antes do limiar. Tema sem trecho na janela e tema com trechos abaixo do limiar têm motivos diferentes (`sem_trechos_na_janela`, `abaixo_do_limiar`), o que ajuda a calibrar. |
| — passo 2 | Agrupamento guloso único para todos os temas, para o mesmo fato não sair em duas seções. O mesmo trecho achado por dois temas vira uma entrada só. O assunto pertence ao tema de maior prioridade × similaridade, e fica 1 trecho por fonte, no máximo 4 fontes. |
| — passo 3 | Principal = maior score entre específicos (ou geral, se nenhum específico tem material); 1 manchete por tema específico; 1 a 2 assuntos por categoria, contando a principal se ela veio da categoria; sugestões só de auxiliares. O corte por `MaxMaterias` remove o menor score, mas nunca a principal nem o último assunto de uma seção. Manchete dupla quando o 2º maior score é de tema específico e chega a 85% do primeiro. |
| — omitidos | Além do limiar, um tema pode ficar sem matéria porque seus trechos eram o mesmo fato de um tema mais prioritário (`agrupado_em_outro_tema`) ou porque perdeu a vaga no limite (`fora_do_limite`). |
| `Relacionados.Selecionar` | Passo 4: exclui itens do assunto e duplicatas deles (RN04), exclui o que passa do limiar de mesmo fato (seria a mesma notícia de novo), no máximo 1 por dia no fuso do leitor e 2 no total. |
| `Relacionados.NumerarReferencias` | Dá a cada trecho um id curto (`t_1`, `t_2`…) usado nos prompts para citar fonte. O mesmo trecho recebe o mesmo id em toda a pauta. |

### Geração (spec 06)

| Tipo | Função e decisões |
|---|---|
| `ValidadorDeMateria.Validar` | Validação local, sem LLM: fontes citadas existem e incluem pelo menos um trecho da base (CA-06.1), limites de tamanho (título 70, linha fina 140, texto 150 a 450, texto opcional no formato breve), exatamente um " + " na manchete dupla, e nenhuma sequência de 13 palavras igual a um trecho (RN02). A cópia é conferida campo a campo. Os problemas saem em português porque voltam para o redator. |
| `InterpretadorRedacao` | Lê o JSON do redator e do verificador. Verificador que diz "aprovada" mas lista afirmação não sustentada conta como reprovado (RN01). |
| `RedatorExtrativo` | O modo sem LLM, sem texto corrido e sem passar pelo verificador, porque nada é reescrito (RN01). **Título** = a manchete inteira do veículo, até `TituloExtrativo` (100 caracteres): a mediana das manchetes reais é 75, e cortar em 70 perdia o fato principal. Acima de 100, `DividirManchete` corta na última fronteira de oração (`;` `:` `,` travessão) com pelo menos 30 caracteres, e o resto da manchete vira a **linha fina**, então nada do que o veículo disse se perde; sem fronteira boa, corta em palavra com reticências. **Linha fina** sem manchete cortada = a primeira frase do resumo com informação: pula frases de menos de 4 palavras e chamadas ("Entenda", "Veja", "Saiba"…), corta em 12 palavras, e fica **vazia** se não houver nada útil, porque enchimento atrapalha mais que ajuda. Manchete dupla vira duas matérias. `Encurtar` corta em palavra inteira e não deixa preposição solta no fim. |
| `MontadorDeEdicao.Preencher` | Transforma o rascunho em matérias na ordem da pauta, liga as fontes pelo `item_id` (base e relacionados), grava as descartadas com `verificada = false` e o motivo, e promove o maior score aprovado se a principal caiu. Toda matéria publicada tem pelo menos uma fonte base (CA-06.4). |
| `EdicaoImpressa` | O que o renderizador recebe: só as matérias publicadas, com veículo e data das fontes já resolvidos. Separado da entidade para o PDF não depender do EF e para o corte por espaço trabalhar em memória. |
| `RegrasDoAgendador.PrecisaGerar` | Gera quando o horário do perfil já passou hoje e ainda não há edição de hoje. Dias anteriores nunca, porque a pergunta é sempre sobre hoje. |

### Feedback (spec 08)

| Tipo | Função e decisões |
|---|---|
| `ContextoDeFeedback` | Tudo que interpretar e validar precisa, sem banco: nota, comentário, novo tópico, seções avaliadas, o perfil atual (categorias, subtemas, temas) e o catálogo com a disponibilidade de cada categoria (RN08). |
| `PayloadDeAjuste` | O `payload` de um ajuste como JSON de campos soltos, porque o formato varia por tipo e o LLM manda número ou texto no mesmo campo. Guarda a `descricao` em linguagem natural, então o histórico continua legível mesmo depois que o tema some. |
| `AlvosDoFeedback.Resolver` | De que o leitor está falando ("futebol", "o .NET"): compara por **palavras inteiras**, sem acento nem pontuação, com temas, categorias, subtemas e catálogo, nessa ordem. "net" não casa com "internet". |
| `InterpretadorPorRegras` | O plano de reserva sem LLM. Entende "menos X", "mais X", "pode tirar X", "X está muito raso", "aprofundar X", "resumir X" e "troca X por Y". Passo de prioridade 2 para categoria (uma seção inteira) e 1 para tema. "Mais X" onde X é um subtema vira `adicionar_tema`; onde X é uma categoria ou tema já existente vira aumento de prioridade. O ponto só separa pedidos quando vem seguido de espaço, para ".NET" não virar dois. |
| `ValidadorDeAjustes` | IDs existentes; prioridade em passos de 1 ou 2 entre 1 e 5 (o "de" vira o valor real do perfil, o "para" é cortado no passo máximo); mudança que não muda é descartada; `trocar_categoria` só se a que sai está no perfil e a que entra não está e tem fontes (senão sobrariam 5 ou 3, CA-08.4). Categoria fora das 4 num tema novo vira "sem categoria". |
| `PipelineDeAjustes.Finalizar` | O que todo interpretador faz depois de propor: valida, tira repetição, escreve a descrição ("Diminuir a prioridade de Esportes (3 → 1)") e garante que o novo tópico sempre vira `adicionar_tema` (RF38), a não ser que o tema já exista. |
| `AplicadorDeAjustes.Aplicar` | Aplica os confirmados, puro. A versão do perfil sobe **uma vez** por lote e só se algo foi aplicado; cada ajuste recebe `AplicadoNaVersao`. Tema novo vale a partir da próxima edição que ainda não começou (RN10, CA-08.3) e volta sem embedding para o serviço gerar. Remover desativa, não apaga. Trocar categoria mantém 4: temas específicos da que saiu ficam sem categoria e os gerais dela deixam de valer. |
| `AnonimizadorDeTexto` | Remove e-mails, CPFs e telefones por expressão regular antes da exportação (RNF06). Não pretende achar tudo, só o que a spec pede. |

## Jornal.Infrastructure

### Persistência

| Ponto | Decisão |
|---|---|
| `JornalDbContext.ConfigureConventions` | Toda data vai em UTC. O Npgsql recusa `DateTimeOffset` com offset diferente de zero em `timestamptz`, e os feeds brasileiros mandam `-03:00`. |
| `JornalDbContext.OnModelCreating` | Tabelas no singular, como na spec 01 (`trecho`, `materia_fonte`). O SQL cru da recuperação depende desses nomes. |
| `AddDbContext` com `SplitQuery` | O seed carrega categoria com subtemas e feeds; numa consulta só, isso vira produto cartesiano. |
| `AcervoConfig` | Resumo limitado a 600 (RN02); `link_hash` único (etapa 1 da dedup); `duplicata_de` é auto-relação e o duplicado fica guardado (RF16); índice HNSW com cosseno; índices `(publicado_em)` e `(categoria_id, publicado_em)` para a janela de 24h (CA-01.2). |
| `PerfilConfig` | Apelido único (identifica o usuário na exportação); `subtemas_ids` como `uuid[]`, porque nunca são consultados isoladamente; índice `(perfil_id, ativo)` para a recuperação; `sugestao_auxiliar` única por (perfil, tipo, ref). |
| `EdicaoConfig` | Uma edição por usuário e dia garantida pelo banco (CA-07.4), não pelo código; `materia_fonte` tem o papel na chave, porque um item pode ser base e relacionado; `secoes_avaliadas` em `jsonb`, porque as seções variam por edição; uma avaliação por edição. |
| `EmbeddingConverter` | Converte `float[]` ↔ `vector`. É o que mantém o Core livre de tipos do PostgreSQL. |

### Catálogo e feeds (spec 02)

| Tipo | Função e decisões |
|---|---|
| `SeedCatalogoService` | Carrega o `catalogo.json`. URL ainda não levantada não entra no banco. Feed novo entra **inativo**: só o validador liga um feed (RN08). O embedding vem de `"{nome}: {descricao}"` (RF09), num lote só, e o hash inclui o nome do modelo, para regerar sozinho quando o modelo muda. `--forcar-embeddings` cobre o modelo corrompido que mantém o nome. |
| `FeedValidator` | Os 4 passos da spec 02: responde? é RSS/Atom (com uma tentativa de sanitização)? tem item recente? os itens vêm completos? |
| `LeitorSindicacao` | Tenta o `System.ServiceModel.Syndication` primeiro; qualquer recusa dele (XML inválido, data fora do RFC 822, `<rss>` sem versão) significa só "use o leitor tolerante", nunca "falhe o feed". A sanitização troca entidades HTML que o XML não conhece, escapa `&` solto e remove lixo antes da raiz. Datas com nome de fuso (`BRT`) viram deslocamento. |
| `ValidacaoFeedsService` | Grava uma linha por validação; com `--atualizar`, liga/desliga `feed.ativo` e aprovar zera o contador de falhas. O filtro vem antes da projeção, porque o EF não traduz `Where` sobre record já projetado. |
| `ServicosInfraestrutura` | Dois `HttpClient` com a mesma configuração (timeout, 3 redirects, User-Agent identificável), mas separados: o circuit breaker do validador não derruba a coleta. |

### Coleta (spec 04)

| Tipo | Função e decisões |
|---|---|
| `ColetaService` | Lê feeds em paralelo (no máximo `ParalelismoMaximo`), mas grava em sequência, porque o `DbContext` não aceita uso concorrente. Os hashes conhecidos são carregados de uma vez (etapa 1 da dedup). 3 falhas seguidas desativam o feed; sucesso zera o contador e guarda os cabeçalhos de cache (ETag/Last-Modified). Na primeira coleta de um feed, itens velhos são ignorados para não poluir a janela de 24h. |
| `LeitorDeFeed` | Envia os cabeçalhos de cache. Item sem data recebe a hora da coleta; data no futuro é erro do feed e também vira estimada. |
| `Indexador` | Gera embeddings em lote e aplica a etapa 2 da dedup no primeiro trecho de cada item. Compara também com os itens aceitos **no mesmo lote**, porque a consulta SQL só enxerga o que já foi gravado. Entre 0,82 e 0,93 não é duplicata: é "mesmo assunto", que a recuperação agrupa para citar várias fontes. |

### Perfis

| Tipo | Função e decisões |
|---|---|
| `FabricaDeChat.Criar` | Monta o `IChatClient` pela configuração: `Ollama` (local) ou `OpenAICompatible` (Groq por padrão; serve também para OpenAI e OpenRouter). Sem chave, devolve um `ChatIndisponivel`, que falha cada chamada com a instrução de configurar, em vez de derrubar a partida do site ou do CLI. A chave nunca fica no appsettings: vem de user-secrets (mesmo `UserSecretsId` no Web e no CLI) ou de variável de ambiente. |
| `ExtratorDeTemas` | Monta o prompt `extrair-temas.v1` e pede JSON com temperatura 0. JSON inválido ganha uma segunda tentativa. Falha do provider (rede, modelo não baixado, timeout) vai direto para o fallback, sem repetir: repetir um timeout de CPU dobraria a espera na tela. O timeout é `Ai:Chat:TimeoutSegundos` (300 s), porque um modelo 7B frio em CPU passa dos 100 s padrão do `HttpClient`. |
| `PerfilService.ListarCategoriasAsync` | Todas as categorias ativas; as que não têm feeds suficientes aparecem desabilitadas, com o motivo (RN08). |
| `PerfilService.SugerirAuxiliaresAsync` | Consultas = embeddings das 4 categorias + embeddings dos temas específicos (gerados na hora). |
| `PerfilService.SalvarAsync` | Valida RN07 antes de tocar no banco e RN08 contra a lista atual. Apelido novo cria o perfil na versão 1; apelido existente vira nova versão. Temas removidos são **desativados**, nunca apagados (o histórico precisa deles). Temas novos valem a partir da próxima edição (RN10). Tema geral sem categoria vai para a categoria escolhida mais próxima. O auxiliar aceito reaproveita o embedding do próprio item do catálogo. Cada resposta a sugestão vira (ou atualiza) uma linha em `sugestao_auxiliar`. O embedding é gerado uma vez e reaproveitado para escolher a categoria do tema geral. |
| `PerfilService.RegerarEmbeddingsAsync` | Regera os temas ativos (comando `regerar-temas`), para quando muda o modelo ou a forma do texto embutido. |

### Recuperação

| Tipo | Função e decisões |
|---|---|
| `BuscaVetorial.BuscarAsync` | A consulta do passo 1, usada pela pauta, pelos relacionados e pelo `calibrar`. SQL cru, porque o operador `<=>` é o que usa o HNSW. Liga `hnsw.iterative_scan` na transação: sem isso, o HNSW devolve os vizinhos mais próximos do acervo todo e só depois filtra pela data, e com acervo cumulativo quase nenhum é de ontem. |
| `Recuperador.MontarPautaAsync` | Recarrega o perfil completo, aplica RN10 (temas válidos até a próxima edição), faz uma busca por tema (uma por subtema quando a categoria tem subtemas), chama o `MontadorDePauta`, busca os relacionados só para assuntos de tema específico e numera as referências. Categoria e tema geral filtram pela categoria; específico e auxiliar buscam no acervo todo. |
| `Recuperador.MontarConsultas` | Público e estático para poder ser testado: transforma o perfil na lista de (tema, vetor). |

### Geração, PDF e ciclo (specs 06 e 07)

| Tipo | Função e decisões |
|---|---|
| `RedatorLlm` | Uma chamada por assunto com `Prompts:Manchetes` (exemplos few-shot na mensagem de sistema), temperatura 0,4 e JSON. Até 2 tentativas quando o JSON é inválido (inclusive o HTTP 400 `json_validate_failed` com que o Groq recusa um JSON malformado do próprio modelo) ou a validação local recusa, com os problemas na nova tentativa. Depois, o verificador; reprovada, mais uma redação com "NÃO DIGA"; reprovada de novo, descartada. Sem chave (`ChatIndisponivel`), a edição inteira sai no modo extrativo; se o chat falha num assunto, só ele sai extrativo. O arquivo de prompt é lido a cada edição, então trocar `Prompts:Manchetes` muda o estilo sem recompilar (CA-06.3). |
| `VerificadorLlm` | `Prompts:Verificador`, temperatura 0. Sem JSON válido em 2 tentativas (o HTTP 400 `json_validate_failed` conta como tentativa), lança, e o redator troca a matéria pela versão extrativa. A v2 do prompt explicita os critérios: arredondar pode; mudar o papel de um número, inventar causa e efeito ou dar previsão como fato, não. |
| `RenderizadorPdf` | QuestPDF com licença Community e Source Serif 4 embutida (recurso do assembly). Cabeçalho e principal em largura total; o resto em 2 colunas com `BalanceHeight`, para as colunas terminarem juntas, e `ShowEntire` em cada matéria, para nenhuma ser partida entre colunas. Sem links (`Hyperlink` nunca é usado), só preto e cinza. Páginas contadas com o PdfPig. |
| `Diagramador` | Renderiza e, enquanto passar de `Edicao:MaxPaginas`, tira a matéria de menor score que não seja a principal nem a única da seção; se só sobram seções de uma matéria, o limite de páginas vence. |
| `EntregaEmPasta` | `data/edicoes/{apelido}/{data}-n{numero}.pdf` mais `ultima.pdf`, relativo à raiz do projeto (a pasta do `Jornal.slnx`), para o Web e o CLI gravarem no mesmo lugar. |
| `CicloDiarioService` | As etapas da spec 07, cada uma registrada em `ciclo_execucao`. A edição é gravada como `gerando` antes do PDF, para o corte marcar as matérias e uma falha deixar rastro. Edição do dia já existente é erro (CA-07.4), a não ser com `Refazer`, que mantém o número. Na falha, ciclo e edição do dia ficam `falhou` e a última pronta continua valendo (RN09). |
| `AgendadorEdicaoService` | `BackgroundService` hospedado no Web; confere os perfis a cada `Agendador:IntervaloSegundos` e roda um ciclo por vez. |
| `EdicoesService` | Consultas da página `/edicoes` e do aviso do RN09. A ordenação vem antes da projeção para o record, porque o EF não traduz `OrderBy` sobre record já projetado. |

### Feedback

| Tipo | Função e decisões |
|---|---|
| `InterpretadorFeedback` | `Prompts:InterpretarFeedback` com temperatura 0 e JSON; até 2 tentativas. Sem chat, sem nada a interpretar (nota sozinha não gera ajuste) ou com falha do provider, cai em `InterpretadorPorRegras`. Nos dois caminhos o resultado passa pelo mesmo `PipelineDeAjustes`. Tipo de ajuste fora do conjunto fechado é ignorado. |
| `FeedbackService.AvaliarAsync` | Uma avaliação por edição, editável até a próxima edição ser gerada **e** enquanto nenhum ajuste dela foi confirmado. Refazer troca só os ajustes ainda não decididos. Seções que não existem na edição são ignoradas. |
| `FeedbackService.ConfirmarAsync` | O único ponto que muda o perfil. Os marcados são aplicados, os demais viram `rejeitado`; sem nenhum marcado, a versão não muda (CA-08.2). Os temas novos ganham embedding antes de gravar. A próxima edição é sempre `máximo + 1`, então um ajuste confirmado depois de a edição N+1 existir só vale na N+2 (CA-08.3). |
| `FeedbackService.HistoricoAsync` | Edições (com nota e versão do perfil) e ajustes decididos, em ordem de tempo. |
| `DadosDoTeste` | CSVs `edicoes`, `secoes_avaliadas`, `auxiliares` e `ajustes`, com UTF-8 BOM para o Excel abrir os acentos e o usuário sempre pelo apelido. Comentário e justificativa passam pelo anonimizador (CA-08.5). Excluir apaga o usuário (cascata para perfil, edições, avaliações e ciclos) e a pasta dos PDFs; o acervo fica. |

### Arquivos

| Tipo | Função |
|---|---|
| `LocalizadorDeArquivos.Resolver` | Acha `prompts/` e `data/` subindo pelos diretórios a partir do diretório atual e do executável. O CLI roda da raiz, o Web roda em `src/Jornal.Web` e os testes em `bin/`. |
| `LocalizadorDeArquivos.RaizDoProjeto` / `NoProjeto` | A pasta que tem o `Jornal.slnx`, base das pastas de saída como `data/edicoes`. |

## Jornal.Cli

| Comando | Arquivo | Notas |
|---|---|---|
| `migrar`, `status` | `ComandoBanco` | O status mostra RN08, porque é isso que libera ou bloqueia o onboarding. Mostra também o chat configurado; com `--chat`, faz uma chamada real para conferir endereço, modelo e chave. |
| `seed`, `validar-feeds`, `validar-url` | `ComandoSeed`, `ComandoValidarFeeds`, `ComandoValidarUrl` | `validar-feeds` termina com a lista de categorias abaixo do mínimo (RN08). |
| `coletar` | `ComandoColetar` | Só é falha quando nenhum feed respondeu (RF17). |
| `pauta` | `ComandoPauta` | Imprime a pauta exatamente como o redator vai recebê-la. `--data` sem hora usa o horário do ciclo daquele dia. |
| `calibrar` | `ComandoCalibrar` | `--tema`: os N trechos mais próximos, com a linha do limiar atual. `--pares`: pares de fontes diferentes por faixa de similaridade, para fechar `LimiarMesmoFato`. |
| `regerar-temas` | `Program.cs` | Regera o embedding dos temas dos perfis. |
| `comparar-rag` | `ComandoCompararRag` | A mesma pergunta ao mesmo chat sem contexto e com os trechos do acervo, lado a lado (`LadoALado`). As fontes da coluna da direita vêm do acervo (RF31). Sem chave, mostra os trechos recuperados e para. Use tema descritivo: uma palavra solta pontua baixo. |
| `exportar-teste`, `excluir-usuario` | `ComandoDadosDoTeste` | Exporta os CSVs anonimizados para `data/demo/exportacao` (ou `--saida`). Excluir é irreversível e só roda com `--confirmar`. |
| `gerar` | `ComandoGerar` | Roda o ciclo na hora. `--sem-coleta` usa o acervo atual, `--refazer` gera de novo a edição do dia mantendo o número, `--data` gera a edição de outro dia no horário do perfil (a "edição seguinte" da demo). |

`Program.cs`: o content root é o diretório de trabalho (para `data/` e `prompts/` funcionarem
da raiz), mas o `appsettings.json` é carregado pelo caminho do executável. O log de
infraestrutura fica em `Warning`, a menos que se passe `--verboso`. Ctrl+C cancela o comando em
vez de matar o processo no meio de uma transação.

## Jornal.Web (MVC)

| Peça | Função e decisões |
|---|---|
| `HomeController.Index` → `Views/Home/Index` | A edição de hoje (ou a hora em que ela sai), o aviso do RN09 com a última pronta quando a de hoje falhou, e o botão "Gerar agora". Sem perfil, o convite para o onboarding. |
| `EdicoesController` → `Views/Edicoes/*` | `/edicoes` lista as edições; `/edicoes/{n}` mostra o jornal em HTML, com o mesmo conteúdo do PDF e a lista do que ficou de fora com o motivo; `/edicoes/{n}/pdf` baixa o arquivo; `POST /edicoes/gerar` roda o ciclo sem coleta, porque a coleta leva minutos. |
| `FeedbackController` → `Views/Feedback/*` | `/edicoes/{n}/avaliar` (nota com estrelas, 👍😐👎 por seção, comentário e novo tópico), `/edicoes/{n}/ajustes` (cada mudança proposta em linguagem natural com checkbox marcado, "Confirmar selecionados" e "Descartar todos") e `/historico` (linha do tempo). Se o Ollama não responder ao gerar o vetor do tema novo, a tela avisa e nada é alterado. |
| `PerfilDoNavegador` | Acha o perfil deste navegador (URL, cookie ou o primeiro cadastrado). Os controllers novos usam ele; os três mais antigos ainda repetem a mesma lógica. |
| `PerfilController.Index` → `Views/Perfil/Index` | O perfil salvo, em leitura. |
| `PerfilController.Novo` / `Editar` | Abrem o assistente: `Novo` no passo 1, `Editar` no passo 2 com o perfil atual. |
| `PerfilController.Passo` → `Views/Perfil/Onboarding` + `_Passo*.cshtml` | Um POST por passo. O **passo atual vem do estado protegido, nunca do formulário**, para não dar para pular passos. "Voltar" refaz a tela anterior com o mesmo estado. |
| `EstadoOnboarding` + `ProtetorDeEstado` | O que o assistente juntou viaja num campo oculto cifrado e assinado pelo Data Protection. Nada vai ao banco antes do "Salvar" (RF03), e o navegador não consegue alterar o estado. |
| `FormularioOnboarding`, `LinhaDeTema` | Campos que os passos postam. Cada passo lê só os seus. |
| `OnboardingViewModel`, `PerfilViewModel`, `InicioViewModel` | O formato de cada tela, separado das entidades. |
| `ApelidoDoNavegador` | Cookie com o apelido que o navegador criou ou editou por último; `?apelido=` na URL tem precedência. O MVP não tem login, mas o teste de usuário tem mais de um participante na mesma máquina. |
| `wwwroot/js/onboarding.js` | Contador do passo 2 (o botão só habilita com 4 categorias) e trava dos botões com mensagem de espera ao enviar. Botão desabilitado não é enviado, então a ação vai num campo oculto. |

**Falhas do Ollama no assistente.** As sugestões auxiliares são opcionais: se o embedding falhar,
o passo 5 segue com um aviso. O salvar precisa dos embeddings (CA-03.4): se falhar, a tela avisa
e mantém tudo o que foi preenchido. A extração de temas cai no fallback por frase. Os timeouts de
chat e de embedding são configuráveis (`Ai:Chat:TimeoutSegundos`, `Ai:Embedding:TimeoutSegundos`,
300 s), porque carregar um modelo do disco em CPU passa dos 100 s padrão do `HttpClient`.

**Antiforgery** é global (`AutoValidateAntiforgeryTokenAttribute`): todo POST sem token volta 400.

## Testes

- `Jornal.Core.Tests`: regras puras, sem banco nem LLM. Os vetores são controlados: cada "fato" é
  um eixo, então trechos do mesmo fato têm cosseno 1 e de fatos diferentes, 0.
- `Jornal.Integration.Tests`: PostgreSQL com pgvector em container (Testcontainers), gerador de
  embeddings determinístico pelo texto e servidor HTTP fake para feeds. O teste do `EXPLAIN`
  insere 3 mil trechos e roda `ANALYZE`, porque o planejador só prefere índice com volume e
  estatística.
- Os nomes dos testes começam pelo critério de aceite (`CA_05_2_...`), que é o rastro até a spec.
