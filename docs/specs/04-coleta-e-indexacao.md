# 04 · Coleta e indexação

Cobre: RF13–RF17, RN02.

## Coleta (RF13, RF17)

`ColetaService.ColetarAsync` lê **todos os feeds ativos das categorias usadas por algum perfil**. No MVP,
isso é tudo o que estiver ativo.

- Leitura em paralelo, com no máximo 4 feeds ao mesmo tempo, `HttpClient` com timeout de 20 s e
  política de retry de 1 tentativa extra (Polly via `Microsoft.Extensions.Http.Resilience`).
- Usa `If-Modified-Since` / `ETag` quando o feed oferece (os valores ficam guardados em `feed`).
- Um feed que falha gera uma linha em `coleta_falha`, incrementa `falhas_consecutivas` e a coleta
  **continua** com os outros. O ciclo só aborta se **todos** os feeds falharem.
- Um feed bem-sucedido zera `falhas_consecutivas` e atualiza `ultima_coleta_em`.

### Normalização de um item

| Campo | Origem | Tratamento |
|-------|--------|------------|
| `titulo` | `item.Title` | Remove HTML, decodifica entidades e faz trim |
| `resumo` | `item.Summary`, ou `content:encoded` se o summary vier vazio | Remove HTML, tira o ruído da página (abaixo) e trunca em **600 caracteres** no fim de frase (RN02: nada de matéria inteira) |
| `link` | `item.Links[0]` ou `item.Id` | Canonicaliza: minúsculas no host, sem `utm_*`, `fbclid` e `#fragment` |
| `publicado_em` | `PublishDate`, ou `LastUpdatedTime`, ou o horário da coleta | Item sem data fica com a hora da coleta e um flag `data_estimada` |
| `fonte` | `feed.nome_veiculo` | |
| `categoria_id` | `feed.categoria_id` | Um veículo com feeds em várias categorias gera itens em cada uma, e a deduplicação resolve |

**Ruído da página.** O feed traz junto com a notícia coisas que não são notícia, e o LLM as lia como
fato (conferência do CA-06.6): a legenda de uma foto de arquivo virou anúncio em coletiva, e o
"Melhores momentos" do vídeo virou avaliação do jogo. `LimpezaDoResumo` tira, antes do corte em 600:

- legenda e crédito da foto de abertura do g1 ("Agentes do IBGE Reprodução O Instituto…") e
  legendas com crédito de barra no meio do texto ("Divulgação/ABMAC");
- nome de vídeo do ge ("Avaí 2 x 1 São Bernardo | Melhores momentos | 37ª rodada | Série B");
- rodapés: "O post … apareceu primeiro em …", "Tem alguma sugestão de reportagem?",
  "Initial plugin text";
- chamadas para canal, rede e podcast ("✅ Clique aqui e siga o canal do ge no WhatsApp!").

Na dúvida, o texto fica: apagar uma frase da notícia é pior do que manter uma chamada. O acervo
coletado antes da limpeza passa por ela com `jornal limpar-acervo` (com `--simular`, só mostra o
antes e o depois), que refaz os trechos e os embeddings dos itens que mudaram.

Itens com mais de 7 dias na primeira coleta de um feed são ignorados, para não poluir a janela de 24h.
O seed de acervo da demo usa outra rota (spec 09).

## Deduplicação (RF15)

Em duas etapas, aplicadas nesta ordem:

1. **Mesmo link**: se `link_hash` já existe, o item é ignorado e nem é gravado.
2. **Conteúdo muito similar**: depois de gerar o embedding, o sistema compara com os trechos das
   últimas 72 h. Se a similaridade de cosseno for ≥ 0.93, o item é gravado com `duplicata_de = <id>`
   e **não gera trechos**.

Notícias parecidas mas não idênticas (entre 0.82 e 0.93) **não** são duplicatas. Elas viram o mesmo
*assunto* na recuperação (RF20, spec 05), o que permite citar várias fontes.

## Indexação (RF14)

### Divisão em trechos

Como só usamos título e resumo (RN02), o item é curto. A regra é:

- Texto base: `"{titulo}. {resumo}"`.
- Se o texto base tem até 1.200 caracteres, o item vira **1 trecho** (o caso de quase 100% dos itens).
- Acima disso, divide em janelas de cerca de 800 caracteres, cortando em fim de frase, com 1 frase de
  sobreposição. Todo trecho repete o título no começo, para não perder o contexto.

### Embedding e gravação

- Lotes de 32 textos para `IEmbeddingGenerator.GenerateAsync`.
- Cada `trecho` guarda os metadados desnormalizados (`fonte`, `publicado_em`, `categoria_id`, RF14).
- A indexação é idempotente: processa itens sem trechos e sem `duplicata_de`.
- Uma indexação por vez no banco inteiro, com `pg_advisory_lock`: se a coleta diária do Agendador
  do Windows e o ciclo do site coincidirem, o segundo espera o primeiro e indexa só o que sobrou.
  Sem isso, os dois liam os mesmos pendentes, o segundo batia no índice único `(item_id, ordem)` e
  a edição do dia ficava `falhou` (aconteceu em 05/12/2026).

## Acervo cumulativo (RF16)

- Nada é apagado. O acervo cresce em torno de 13 categorias × 2–3 feeds × ~30 itens por dia,
  ou seja, uns 1.000 itens/dia no máximo. É um volume tranquilo para o pgvector com HNSW.
- Backup: `pg_dump` manual, documentado no README do projeto. O volume Docker é persistente.

## Critérios de aceite

- **CA-04.1** Coletar duas vezes o mesmo feed fake não cria itens novos.
- **CA-04.2** Dois itens com links diferentes e embeddings com similaridade ≥ 0.93 (forçado pelo gerador fake): o segundo fica com `duplicata_de` e 0 trechos.
- **CA-04.3** Com 3 feeds e 1 deles devolvendo 500, a coleta grava os itens dos outros 2 e 1 `coleta_falha`.
- **CA-04.4** Nenhum `item.resumo` passa de 600 caracteres nem contém tags HTML.
- **CA-04.5** Link com `?utm_source=x#topo` e o mesmo link sem esses parâmetros geram o mesmo `link_hash`.
