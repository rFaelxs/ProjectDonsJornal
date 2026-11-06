# Calibração dos limiares

A spec 09 manda anotar aqui os valores escolhidos e a justificativa, a partir de dados reais.
Este documento começa com a primeira medição real, feita no fim do M2. **Os valores em uso são os da
[medição 2](#medição-2--06112026-m3-valores-adotados).**

## Medição 1 — 01/11/2026

**Acervo**: 295 itens, 294 trechos, coletados numa execução única de `jornal coletar` sobre os
16 feeds ativos. Modelo de embedding: `bge-m3` (1024 dimensões).

> Ressalva: é **um dia** de coleta. A calibração definitiva é do M3, com vários dias acumulados
> e com os temas reais do perfil da demo. O que está abaixo é sinal forte, não conclusão.

### O problema: `LimiarSimilaridade = 0.55` zeraria toda edição

Similaridade de cosseno entre o vetor de consulta e o trecho mais próximo das últimas 24 h:

| Consulta | Melhor similaridade | Resultado no topo | Passa em 0.55? |
|---|---|---|---|
| Categoria "Tecnologia e IA" (descrição completa) | **0,539** | "O que são parâmetros de modelos de IA?" — correto | ❌ |
| Tema "inteligência artificial e novos modelos de IA" | **0,481** | "O que são parâmetros de modelos de IA?" — correto | ❌ |
| Tema "concurso público, edital e inscrições" | **0,471** | "Gabarito Detran SP extraoficial" — correto | ❌ |
| Tema "cibersegurança, vazamento de dados e ataques hacker" | **0,377** | "Suspeita de vazamento da Bola de Ouro" — **falso positivo** | ❌ |

Com o limiar proposto de 0,55, **nenhuma dessas consultas produziria material**. Todos os temas
cairiam em `Omitidos` com motivo `abaixo_do_limiar` e a edição sairia vazia — só com a marca de
fim (RF32).

### Por que o 0,55 era alto

O `bge-m3` comprime as similaridades de texto curto em português numa faixa estreita, na prática
entre 0,33 e 0,55. O valor 0,55 da spec 00 foi uma proposta a calibrar, e correspondia melhor à
escala de outros modelos de embedding, onde o espalhamento é maior.

Vale notar a assimetria: a consulta por **descrição de categoria** (0,539) pontua mais alto que a
consulta por **tema específico curto** (0,481), porque a descrição é um texto mais longo e mais
parecido em forma com o trecho. Isso sugere que categoria e tema específico talvez precisem de
limiares diferentes — a decidir no M3.

### Proposta: `LimiarSimilaridade = 0.43`

O que esse valor faz com os dados medidos:

- ✅ aceita "inteligência artificial" (0,481) e "concurso público" (0,471), ambos com resultado correto;
- ✅ aceita a categoria "Tecnologia e IA" (0,539);
- ✅ **rejeita** o falso positivo de "cibersegurança" (0,377), que trouxe notícia de futebol;
- deixa uma margem de 0,04 acima do falso positivo e de 0,04 abaixo do verdadeiro positivo mais fraco.

Não foi aplicado ainda no `appsettings.json`: a spec 09 coloca a calibração no M3, com o comando
`jornal calibrar --tema "<texto>"` e com mais dias de acervo. Trocar agora, com uma amostra de um
dia, seria trocar um palpite por outro.

### Os outros limiares

| Parâmetro | Proposto | Situação |
|---|---|---|
| `LimiarDuplicata` (0.93) | 0,93 | **Parece bom.** Em 295 itens achou 1 duplicata, e ela é real: a Gazeta Esportiva publicou o mesmo texto em dois links. Nenhum falso positivo. |
| `LimiarMesmoFato` (0.82) | 0,82 | **Não medido.** Precisa de um fato coberto por várias fontes no mesmo dia, que esta amostra não tem de forma clara. |
| `LimiarRelacionados` (0.60) | 0,60 | **Não medido.** Precisa de acervo com 30 dias (RF21). Provavelmente alto demais pelo mesmo motivo do 0,55. |

## O que medir no M3

1. Rodar `jornal calibrar --tema "<texto>"` com os 2 ou 3 temas específicos reais do perfil da demo.
2. Repetir com 7 dias de acervo, para ver se a faixa de similaridade se mantém.
3. Verificar se categoria e tema específico precisam de limiares separados.
4. Encontrar um fato com cobertura em 3+ fontes e medir o agrupamento, para fechar `LimiarMesmoFato`.

## Medição 2 — 06/11/2026

**Acervo**: cerca de 1 100 itens entre 30/10 e 06/11 (coleta diária ligada). Perfil `demo`:
categorias Tecnologia e IA, Carreira e emprego, Economia e finanças, Esportes; temas específicos
"cibersegurança", "vazamentos de dados", "concurso do Banco Central", "novidades do .NET",
"Copa do Mundo de 2026"; tema geral "reforma tributária". Janela de 24 h, referência 06/11 10:38.

### `jornal pauta --apelido demo` com o limiar atual (0,55)

Saem 6 matérias, quase todas de categoria. De 5 temas específicos, só "concurso do Banco Central"
(0,572) passa; a seção Esportes some (melhor 0,501) mesmo tendo dezenas de notícias do dia.

### O que há no topo de cada tema

Gabarito manual (✅ notícia certa para o tema, ❌ falso positivo):

| Tema (forma salva hoje) | Topo | Similaridade | |
|---|---|---|---|
| vazamentos de dados | FGC sofre invasão e notifica investidores sobre dados vazados | 0,653 | ✅ |
| concurso do Banco Central | Concurso Bacen: escolaridade de técnico depende de Lula | 0,589 | ✅ |
| novidades do .NET | Intel prepara linha de processadores para notebooks | 0,518 | ❌ |
| cibersegurança | FGC alerta para vazamento de dados de investidores | 0,427 | ✅ |
| Copa do Mundo de 2026 | Guia da Copa Paraíba 2026 | 0,380 | ❌ |

**Nenhum limiar absoluto separa os dois grupos**: o falso positivo de ".NET" (0,518) pontua mais
que o acerto de "cibersegurança" (0,427). O nível de similaridade depende da consulta: uma palavra
solta ("cibersegurança") tem teto baixo para tudo, inclusive para o que é certo.

### Duas mudanças testadas

**1. Tema expandido.** Embutir o tema como uma frase descritiva, no estilo da descrição das
categorias (ex.: "Cibersegurança: ataques hacker, invasões de sistemas, vazamento de dados, golpes
digitais, malware e ransomware"). Acertos sobem (ciber 0,427 → 0,547; Bacen 0,589 → 0,712) e o
falso positivo de .NET cai (0,518 → 0,472). Sozinho não basta: "Copa Paraíba" sobe para 0,519.

**2. Margem sobre o fundo.** Em vez do valor absoluto, olhar quanto o topo se destaca da mediana
dos 20 mais próximos. Notícia certa se destaca; falso positivo é só "o menos distante" de um
fundo homogêneo.

| Tema | Forma | Topo | Mediana top 20 | Margem |
|---|---|---|---|---|
| cibersegurança ✅ | curta | 0,402 | 0,343 | 0,059 |
| cibersegurança ✅ | expandida | 0,547 | 0,372 | **0,175** |
| vazamentos de dados ✅ | curta | 0,529 | 0,381 | 0,149 |
| concurso do Banco Central ✅ | curta | 0,572 | 0,426 | 0,146 |
| concurso do Banco Central ✅ | expandida | 0,712 | 0,494 | **0,218** |
| novidades do .NET ❌ | curta | 0,476 | 0,418 | 0,057 |
| novidades do .NET ❌ | expandida | 0,472 | 0,412 | **0,060** |
| Copa do Mundo de 2026 ❌ | curta | 0,456 | 0,368 | 0,088 |
| Copa do Mundo de 2026 ❌ | expandida | 0,519 | 0,457 | **0,062** |

(As formas curtas aqui já incluem o sufixo de categoria que o perfil usa, `"{texto} ({categoria})"`.)

Com a forma curta, a margem também não separa (ciber ✅ 0,059 < Copa ❌ 0,088). **Com a forma
expandida, separa com folga**: acertos ≥ 0,175, falsos positivos ≤ 0,062.

### Categorias

A busca de categoria já é filtrada pela categoria, então quase todo trecho dela é aceitável; o
limiar só serve para não encher a seção de notícia fraca. Com 0,55, Esportes some num dia com
dezenas de notícias. Categoria precisa de limiar próprio e mais baixo (0,45 cobre os dados
medidos: Tecnologia 0,544, Esportes 0,501, Carreira 0,570, Economia 0,608).

### Ressalvas

Amostra pequena: 5 temas, um dia de referência, gabarito feito à mão. Os números servem para
escolher a forma do critério; o corte exato (0,10 de margem) deve ser conferido de novo com outros
dias via `jornal calibrar`.

## Medição 2 — 06/11/2026 (M3, valores adotados)

**Acervo**: 1.246 itens, 1.236 trechos, 10 duplicatas, de 30/10 a 06/11 (8 dias). 349 trechos na
janela de 24h. Perfil de teste `demo` com as 4 categorias da demo, o subtema Cibersegurança e os
temas que o LLM extraiu do texto livre (com uma correção manual na revisão).

Comandos: `jornal calibrar --tema "<texto>" --top 8` para cada tema e `jornal calibrar --pares`.

### Achado 1: o sufixo "(categoria)" no embedding do tema piora a busca

A spec 03 mandava embutir `"{texto} ({categoria})"`. Comparando o melhor trecho de cada forma:

| Tema | Com sufixo | Sem sufixo |
|---|---|---|
| cibersegurança | 0,402 "IA: nada será como antes" ❌ (FGC fora do top 8) | 0,427 "FGC alerta para vazamento de dados" ✅ |
| concurso do Banco Central | 0,572 "Concurso Bacen…" ✅ | 0,589 "Concurso Bacen…" ✅ |
| reforma tributária | 0,404 "Durigan: não há fórmula mágica" ~ | 0,512 "novos impostos não trazem aumento de carga tributária" ✅ |
| Copa do Mundo de 2026 | 0,456 jogo do Pernambucano ❌ | 0,380 (nenhuma notícia da Copa no período) ✅ omitido |

O sufixo puxa o vetor para o assunto genérico da categoria. **Decisão: o tema é embutido sem a
categoria** (`RegrasPerfil.TextoParaEmbedding`). A categoria continua guardada e decide a seção
e o filtro da busca. `jornal regerar-temas` regera os temas já salvos.

### Achado 2: categoria e tema específico precisam de limiares diferentes

A consulta de categoria filtra pelos feeds da própria categoria, então qualquer trecho que volta
já é do assunto. Os melhores trechos por categoria: Tecnologia 0,643, Economia 0,608, Carreira
0,570, Esportes 0,501. Com 0,55, Esportes ficava sem seção mesmo tendo dezenas de notícias.

Para temas específicos (sem filtro), os verdadeiros positivos ficaram entre 0,51 e 0,65 e os
temas sem notícia no período ficaram em 0,38 a 0,48, com uma exceção (abaixo).

| Parâmetro | Antes | Adotado | Justificativa |
|---|---|---|---|
| `LimiarSimilaridade` (específico e auxiliar) | 0,55 | **0,50** | Aceita Bacen 0,589, "vazamentos de dados" 0,653, reforma tributária 0,512; rejeita Copa 0,380 |
| `LimiarSimilaridadeCategoria` (categoria e geral) | — | **0,45** | O filtro por categoria garante o assunto; 0,45 mantém as 4 seções com folga |

**Falso positivo conhecido**: "novidades do .NET" não tem notícia no período, mas o melhor
trecho ("Intel prepara processadores", 0,518) passa de 0,50. Subir para 0,52 eliminaria esse
caso e também a reforma tributária (0,512). Nenhum limiar absoluto separa os dois; fica para o
verificador do M4 (RN01) descartar a matéria que não fala do tema, e para uma possível regra
relativa (distância entre o 1º e o 2º trecho) se o caso se repetir.

"cibersegurança" sozinho (0,427) fica abaixo de 0,50: palavra isolada pontua pouco no bge-m3.
No perfil `demo` isso não faz falta, porque "vazamentos de dados" e o subtema Cibersegurança
trazem a mesma notícia.

### Achado 3: `LimiarMesmoFato` — 0,82 deixava fontes do mesmo fato separadas

Pares de trechos de fontes diferentes na janela de 24h, por faixa:

| Faixa | Pares | O que são |
|---|---|---|
| [0,85, 0,90) | 12 | Todos o mesmo fato (Vitória × Fluminense, IBGE 27 mil vagas, ingressos da Libertadores) |
| [0,82, 0,85) | 6 | Todos o mesmo fato (FGC, TCE-GO, disquetes nos EUA, Botafogo-SP) |
| [0,78, 0,82) | 6 | Todos o mesmo fato (Sefaz SP, BYD, IBGE em outra fonte, Abel, Viveros, Kaio Jorge) |
| [0,75, 0,78) | 9 | Quase todos o mesmo fato; **primeiro erro em 0,771** (ofertas de dois Galaxy diferentes) |
| [0,70, 0,75) | 17 | Misturado: mesmo jogo em matérias diferentes, mas também Sefaz SC × Sefaz SP (0,744) e dólar de dois dias (0,727) |

**Adotado: 0,78**, logo acima do primeiro agrupamento errado. Na pauta, o vazamento do FGC passou
a sair com 2 fontes (Tecnoblog e Agência Brasil, par em 0,849) e o concurso da PM-SP também.

### Achado 4: `LimiarRelacionados` — 0,60 trazia "mesmo gênero", não "mesmo assunto"

Com 0,60, a notícia do concurso do Bacen ganhou como relacionados um concurso da ALE-AC (0,642)
e o do IBGE (0,620). Buscando o acervo de 10 dias com o texto da própria notícia, não há nenhuma
notícia anterior do concurso do Bacen: o certo é não ter relacionado. Assuntos vizinhos, mas
diferentes, chegam a 0,74 (Sefaz SC × SP); o mesmo fato começa em 0,78.

**Adotado: 0,70.** A faixa útil dos relacionados fica entre 0,70 e 0,78 (abaixo do mesmo fato).
É o limiar com menos evidência: ainda não houve, no acervo, um assunto acompanhado por vários
dias. Rever quando o acervo tiver 30 dias (RF21).

### `LimiarDuplicata` (0,93): mantido

O par mais parecido entre fontes diferentes ficou em 0,897, e nenhum par caiu entre 0,90 e 0,93.
As 10 duplicatas marcadas são textos idênticos publicados em dois links.

### Ainda a medir

1. Relacionados com 30 dias de acervo e um assunto que se desenrole por vários dias.
2. Se o falso positivo do tipo ".NET" se repete com outros temas sem notícia; se sim, testar a
   regra relativa.
