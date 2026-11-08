# Conferência das matérias (CA-06.6)

O critério da [spec 06](specs/06-geracao-da-edicao.md): "Avaliação manual, numa amostra de 20 matérias
reais: nenhuma com fato inventado."

**Situação em 07/11/2026: não atendido.** Na rodada 3, com a versão final dos prompts v2, 7 de 14
matérias redigidas pelo LLM tinham um fato errado. As causas e as correções propostas estão no fim.

## Método

Cada matéria publicada é comparada, afirmação por afirmação (título, linha fina e texto), com os
trechos que a originaram (`materia_fonte`). A consulta que lista as matérias com os trechos está em
[`scripts/materias-com-fontes.sql`](../scripts/materias-com-fontes.sql):

```bash
docker exec -i jornal-postgres psql -U jornal -d jornal -x -P pager=off < scripts/materias-com-fontes.sql
```

Matérias do modo extrativo ficam fora da amostra, porque não são redigidas.

| Veredito | Quando |
|---|---|
| ✓ | Tudo o que a matéria afirma está nos trechos. |
| ⚠ | O mesmo fato, com grau ou palavra deslocados, sem que o leitor aprenda algo falso. |
| ✗ | O leitor aprende um fato falso ou sem fonte: número, nome, data, cargo, causa, consequência ou atribuição que o trecho não traz ou contradiz; número ou data com o papel trocado (nível × variação, total × parte, detectado × ocorrido); previsão dada como fato. |

Arredondar não é erro (decisão de 07/11/2026): "cerca de 166 mil" para 166,2 mil passa. Na linha
fina do dólar da rodada 1, o erro não foi o arredondamento, foi o "para" que sumiu.

## Rodada 1 · prompts v1 · demo, 06/11

5 matérias publicadas: **4 ✗**, 1 ⚠. A edição foi refeita depois, e os textos não estão mais no banco.

| Assunto | | O que a matéria disse × o trecho |
|---|---|---|
| Concurso do Banco Central | ✗ | "o Banco Central anunciou", "técnico aceita nível médio" e "abre vagas"; o trecho diz que a escolaridade de técnico "depende de Lula" e fala em "deve contar", não em vagas abertas |
| Concurso da JUCESP | ✗ | "o edital não detalha número": não está no trecho |
| Dólar na abertura | ✗ | "impulsionado por"; o trecho diz "com foco em" |
| Dólar roça R$ 5,49 | ✗ | linha fina: a bolsa "recua cerca de 166 mil pontos"; o trecho diz que recuou para 166,2 mil (o nível virou a queda) |
| Concursos 2026 | ⚠ | vagas "anunciadas" onde o trecho diz "previstas"; a própria fonte traz 160 mil e 100 mil |

## Rodada 2 · v2 em rascunho · demo, 06/11 refeita em 07/11

7 matérias publicadas: **2 ✗**, 2 ⚠, 3 ✓. O verificador barrou "expectativa de dados de emprego
americano e do PMI brasileiro", e o ao vivo do InfoMoney saiu como `sem_base`.

| Matéria | | Por quê |
|---|---|---|
| FGC sofre invasão e alerta investidores sobre risco de golpes | ✗ | "em 26 de outubro sofreu acesso"; o trecho diz que o incidente foi detectado em 26/10 (detectado × ocorrido). Saiu como ⚠ na primeira leitura e foi corrigido pela regra do papel da data. |
| Governo do DF anuncia concursos 2026 em várias áreas | ✗ | "o GDF divulgou os editais"; quem lista é o Gran Cursos, e o GDF "prevê" |
| Guia de concursos abre milhares de vagas com salários de até R$ 32 mil | ⚠ | o guia "abre" vagas; no trecho, ele as reúne |
| Dólar balança perto de R$ 5,45 com Selic mantida em 13,75% | ⚠ | o PMI brasileiro aparece como "indicador externo" |
| Siri ganha superpoderes na beta do iOS 27.3 | ✓ | |
| IA avança: agentes precisam de dados para agir | ✓ | |
| Abel celebra 6 a 1 do Palmeiras e reconhece força do Flamengo | ✓ | |

Depois desta rodada, os prompts ganharam as regras da versão final: a evidência copiada do trecho em
cada afirmação, a atribuição ao veículo quando ele lista ou analisa, previsão que não vira fato e
detectado × ocorrido.

## Rodada 3 · v2 final · Rafael nº2 e demo nº2 (07/11), demo nº3 (08/11)

14 matérias publicadas pelo LLM: **7 ✗**, 3 ⚠, 4 ✓. Outras 6 foram descartadas antes de publicar
(3 pelo verificador, 2 pela validação local, 1 sem base), e 1 matéria extrativa ficou fora da amostra.

| Matéria | | Por quê |
|---|---|---|
| Trump chama IA de 'ouro' e quer expandi‑la após queda tech | ✗ | o texto chama Trump de "ex-presidente"; o trecho diz "presidente" |
| Concurso público tem mais de 27 mil vagas iminentes em novembro | ✗ | o trecho traz 27.200 no título e "neste apanhado, somamos mais de 12.490 vagas…" no corpo, sem dizer como os dois se relacionam; a matéria fez do 12.490 o total. E diz "o próximo mês" onde o trecho diz novembro. |
| Sport perde 3 a 2 para Operário; Raí, Habraão e Barletta entre piores | ✗ | "o confronto entrou nos melhores momentos da competição"; "Melhores momentos" é o nome do vídeo de lances |
| Japão lança pacote emergencial de cibersegurança com IA | ✗ | "IA para monitoramento" não está no trecho; "conforme anunciado pela primeira-ministra em coletiva" vem da legenda de uma foto de arquivo |
| Palmeiras goleia Remo e mantém caça ao Flamengo | ✗ | "segundo a análise da Data Fifa"; a Data Fifa é a pausa do calendário, e a análise é do colunista |
| AMD foca em data centers após IA impulsionar receita | ✗ | "a AMD anunciou que vai priorizar"; o trecho diz que a AMD "agora prioriza", sem anúncio. É o mais leve dos ✗. |
| CBS: alíquota estimada em 11,3% gera críticas ao setor produtivo | ✗ | no título, a crítica é "ao" setor produtivo; no trecho, ela vem dele. O texto acerta. |
| Hackers invadem freezers de bancos de sangue na França | ⚠ | "comprometendo bancos de sangue": consequência deduzida do ataque |
| Tajani denuncia vazamento de dados na dark web | ⚠ | "os dados da família"; o trecho diz que os criminosos "envolveram sua família" |
| Trader vira de -5 mil a +12,7 mil após análise macro | ⚠ | "o ETF EWZ" está certo, mas "ETF" vem de fora do trecho |
| Concursos 2027 prometem ampla oferta de vagas | ✓ | |
| Dólar sobe para R$ 5,51 e Ibovespa avança 1,4% | ✓ | o nível ficou como nível: "para R$ 5,51", "atingindo 168,5 mil pontos" |
| Mais de 30 editais de concursos de prefeituras abertos | ✓ | |
| Concurso UFBA tem provas em 20/12 e 139 vagas imediatas | ✓ | |

## O que os erros da rodada 3 têm em comum

1. **Ruído da página lido como fato.** O RSS traz legenda de foto, nome de vídeo e chamadas junto com
   a notícia. A legenda de uma foto de arquivo virou anúncio em coletiva, e o "Melhores momentos" do
   vídeo virou avaliação do jogo.
2. **Fonte curta, texto obrigatório.** O prompt pede de 220 a 420 caracteres, e a validação recusa
   menos de 150. Quando a base é só uma manchete e uma frase, o modelo completa com o que não está no
   trecho: "anunciou", "para monitoramento", "melhores momentos".
3. **Conhecimento de fora.** "Ex-presidente" vem do treino do modelo, não do trecho.
4. **Leitura errada do trecho.** A Data Fifa virou autora de uma análise, e a crítica do setor virou
   crítica ao setor.

O verificador aprovou as 14. Ele roda no mesmo modelo, com as mesmas falhas de leitura, e as regras
do v2 não seguraram esses casos.

## Correções propostas

| Correção | Ataca | Como medir |
|---|---|---|
| Limpar o trecho antes do prompt: legenda e crédito de foto, nome de vídeo, "O post … apareceu primeiro em", "Initial plugin text", "Tem alguma sugestão de reportagem?" | 1 | Teste com os trechos reais desta rodada |
| Base curta vira matéria breve (só título e linha fina), em vez de exigir texto | 2 | Nova amostra |
| Regras no prompt: cargo e título da pessoa como estão no trecho; a opinião do colunista não vira fato | 3 e 4 | Nova amostra |
| Verificar com outro modelo, que precisa ser liberado no Groq | todos | Nova amostra |

A próxima amostra precisa de 20 matérias redigidas. Para não refazer as edições da demo, o `gerar`
pode ganhar um modo de ensaio, que redige e verifica sem gravar a edição.
