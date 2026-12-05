# Conferência das matérias (CA-06.6)

O critério da [spec 06](specs/06-geracao-da-edicao.md): "Avaliação manual, numa amostra de 20 matérias
reais: nenhuma com fato inventado."

**Situação em 05/12/2026: não atendido, e fica como limitação conhecida do projeto.** Na rodada 5,
a primeira com 20 matérias ou mais, 5 de 23 matérias redigidas pelo LLM nas edições reais de 23 e
24/11 tinham um fato errado (22%). Com os prompts v2, na rodada 3, eram 7 de 14 (50%). Das 15
matérias breves, 1 errou; das 8 com texto, 4. O que falta para o critério passar está no fim.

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

## Correções

| Correção | Ataca | Situação em 11/11 |
|---|---|---|
| Limpar o resumo: legenda e crédito de foto, nome de vídeo, "O post … apareceu primeiro em", "Initial plugin text", "Tem alguma sugestão de reportagem?", chamadas para WhatsApp | 1 | Feita na coleta (`LimpezaDoResumo`, spec 04). `jornal limpar-acervo` limpou 1.181 itens antigos e refez 1.169 trechos |
| Base curta vira matéria breve (só título e linha fina), em vez de exigir texto | 2 | Feita: menos de 250 caracteres além das manchetes (`ProfundidadeDaRedacao`, spec 06) |
| Regras no prompt: cargo como está no trecho, quem faz e quem recebe, opinião continua opinião, total × parte | 3 e 4 | Feita nos prompts v3, com um exemplo de atribuição no verificador |
| Recusar na validação local a matéria que fala da fonte ("a matéria indica que…") | estilo | Feita depois da rodada 4; "o artigo indica" entrou depois da rodada 5 |
| Verificar com outro modelo, que precisa ser liberado no Groq | todos | Não feita |

O `jornal gerar --ensaio` redige e verifica sem gravar a edição e grava um relatório com cada
matéria ao lado dos trechos em `data/ensaios/`. É assim que a rodada 4 foi feita.

## Rodada 4 · v3 · ensaio do perfil Rafael, 11/11

Duas passadas sobre a mesma pauta. Na primeira, o título "Goiás anuncia editais e previsão de vagas
em concursos 2026" repetiu o erro de atribuição da rodada 2, e o verificador aprovou. O v3 ganhou
então a regra com o exemplo ("tem editais abertos e previstos", não "anuncia editais") e um exemplo
fictício do mesmo caso no verificador. A tabela é da segunda passada: 7 matérias publicadas,
**2 ✗**, 2 ⚠, 3 ✓. O assunto restante foi `sem_base`: uma página de jogo do ge, sem fato.

| Matéria | | Por quê |
|---|---|---|
| Espionagem chinesa pressiona imagem da Nvidia | ✗ | o título dá a suspeita como fato; o texto diz que a mulher "atuava como espiã chinesa para contornar controles de exportação", e o trecho atribui a suspeita de contornar os controles à Megaspeed, a empresa |
| Goiás tem editais de concursos 2026 abertos e previstos | ✗ | o título passou a estar certo; o texto diz que os editais saíram "a partir da" LOA, ligação que o trecho não faz, e abre com "A matéria indica que" |
| Disney e Adobe unem IA para cinema e parques | ⚠ | "cinema" onde o trecho diz "produções audiovisuais" |
| Dólar recua e governo negocia ajuste fiscal de 0,5% do PIB 2027 | ⚠ | "negocia" e "avança na negociação" onde o trecho diz "negociou" |
| IBGE abre 27 mil vagas no concurso 2026 | ✓ | |
| Ibovespa ao vivo: Bolsa, dólar e juros em foco; futuros EUA mistos | ✓ | o fato está certo, mas é uma chamada de cobertura ao vivo |
| Arthur Elias garante Marta nos planos da Copa 2027 | ✓ | |

Quatro das sete saíram breves pela regra da base curta, e nenhuma das breves teve ✗. Os dois ✗ são
de relação entre fatos: uma finalidade ("para contornar") e uma origem ("a partir da") que o trecho
não dá, e um fato da empresa passado para a pessoa. Depois desta rodada, o verificador v3 ganhou
essas três regras, e a validação local passou a recusar "a matéria indica". Ainda não foram medidas.

Duas matérias caíram na validação da primeira passada por tamanho, não por fato: o texto da Nvidia
com 524 caracteres (o máximo é 450) e a linha fina da Marta com 151 (o máximo é 140). Na segunda
passada, as duas saíram dentro dos limites.

A próxima amostra vem das edições reais de 12/11 em diante, que já saem com tudo isto. Um ensaio
leva de 30 a 75 minutos no plano gratuito do Groq, e cada um gasta o limite diário de tokens que as
edições do dia seguinte usam.

## Rodada 5 · v3 · edições reais de 23 e 24/11

A amostra são as quatro edições mais recentes com matérias redigidas, da mais nova para a mais
antiga, até passar de 20 matérias: demo nº15 e Rafael nº14 (24/11), demo nº14 e Rafael nº13 (23/11).
Pegar as mais recentes, e não as melhores, evita escolher a dedo. Todas as edições desde 12/11 saíram
com a versão final do v3 e com a recusa do "a matéria indica"; as de 19 e 25/11 saíram inteiras no
modo extrativo e não entram. A matéria extrativa da demo nº14 também ficou fora.

23 matérias: **5 ✗**, 6 ⚠, 12 ✓. O verificador aprovou as 23.

| Edição | Matéria | | Por quê |
|---|---|---|---|
| demo nº15 | Concurso Bacen abre 150 vagas + LaLiga tem dados vazados | ✗ | "abre 150 vagas"; o trecho diz que o edital "pode sair já nos próximos dias". A linha fina e o texto acertam ("pode ser publicado em breve"). É o erro da rodada 1, agora só no título |
| demo nº15 | EUA processam Binance para recuperar mais de US$ 1 bi em cripto | ✗ | a ação não é contra a Binance: o Departamento de Justiça "entrou com uma ação para recuperar" criptomoedas roubadas por hackers norte-coreanos "durante um ataque à Binance" |
| demo nº14 | HSPM SP autoriza 11 vagas e salário de até R$ 8,9 mil | ✗ | o hospital não autoriza, é autorizado; o texto acerta ("recebeu autorização oficial"). É o caso da CBS na rodada 3: quem faz e quem recebe trocados no título |
| demo nº14 | Estudo prevê até 22 mil policiais no concurso da PRF | ✗ | "o próximo concurso pode chegar a 22 mil policiais"; o trecho diz que o estudo "prevê até 22 mil policiais" e liga o novo efetivo aos concursos, sem dizer que os 22 mil são vagas de um concurso (total × parte) |
| Rafael nº13 | Focus eleva inflação e dólar, Selic a 13% em 2027 | ✗ | linha fina: "IPCA sobe para 5,12% e dólar para R$5,50"; são projeções do Focus para 2027 (previsão dada como fato) |
| demo nº15 | 733 vagas na Prefeitura do Rio com foco em quem não tem experiência | ⚠ | as 733 vagas são "em diversas áreas", e entre elas há "centenas de oportunidades" para quem não tem experiência. "Com foco" exagera |
| demo nº15 | Ibovespa sobe 1% e dólar recua 2% com índices EUA em queda | ⚠ | "índices EUA" onde o trecho diz índices futuros; a linha fina acerta |
| demo nº15 | Dólar recua até 2% com notícia de PEC de contenção de gastos | ⚠ | linha fina: "após divulgação de PEC"; o trecho diz "após notícia sobre PEC" |
| Rafael nº14 | Dólar recua até 2% após notícia de PEC de contenção de gastos | ⚠ | linha fina: "após anúncio de PEC". Diferente do "a AMD anunciou" da rodada 3, o anúncio não é atribuído a ninguém |
| demo nº15 | App de IA, parceiro de Santos e Corinthians, chega à Europa | ⚠ | linha fina: "já usada por Santos e Corinthians"; o trecho diz "parceiro" |
| Rafael nº13 | Itupeva publica editais com 79 vagas imediatas | ⚠ | cadastro de reserva "para outros cargos"; o trecho diz 79 vagas imediatas "além da formação de cadastro de reserva (CR), para diversos cargos" |
| Rafael nº14 | 733 vagas na Prefeitura do Rio têm inscrições abertas | ✓ | |
| Rafael nº14 | Smartwatches em promoção: três opções na Amazon | ✓ | |
| Rafael nº14 | Maranhão tem vagas previstas em concursos 2027 | ✓ | o fato está certo, mas o texto diz "o artigo indica", que a validação local ainda não recusava |
| Rafael nº14 | Bolsa sobe 1% e dólar recua 2% com foco nas medidas fiscais | ✓ | |
| Rafael nº14 | App de IA revela talentos e chega à Europa | ✓ | |
| demo nº14 | Focus projeta inflação de 5,12% e dólar a R$5,50 em 2027 | ✓ | o mesmo trecho do ✗ do Rafael nº13, com a projeção dita como projeção |
| demo nº14 | Ibovespa ao vivo: Bolsa, dólar e juros em foco | ✓ | |
| Rafael nº13 | Botafogo x São Paulo agita Brasileirão 2026 | ✓ | não tem fato: a fonte é a página de serviço do jogo |
| Rafael nº13 | Computação quântica vira alvo da cibersegurança | ✓ | |
| Rafael nº13 | Japaraíba abre editais para contratação temporária | ✓ | |
| Rafael nº13 | Juros sobem com dólar e Lula critica pressão por novos ministros | ✓ | |
| Rafael nº13 | Santos x Grêmio: tudo sobre o duelo no Brasileirão 2026 | ✓ | não tem fato, como o do Botafogo |

### O que a rodada 5 mostra

1. **O erro mudou de lugar.** Ruído da página e conhecimento de fora, as causas 1 e 3 da rodada 3,
   não apareceram. Quatro dos cinco ✗ estão no título ou na linha fina, e em dois deles o texto da
   mesma matéria acerta. Ao comprimir o fato em 100 caracteres, o modelo perde o modo ("pode sair"
   vira "abre", projeção vira número) ou troca quem faz por quem recebe.
2. **A matéria breve é a parte segura.** 1 ✗ em 15 breves, contra 4 em 8 matérias com texto. A regra
   da base curta (rodada 4) funcionou onde foi aplicada.
3. **O verificador não pega o título.** Ele aprovou os cinco, e as regras que eles quebram (previsão
   não vira fato, quem faz e quem recebe) já estão no v3 dele, com exemplo. Roda no mesmo modelo do
   redator.

O mesmo trecho do Focus saiu certo numa edição e errado na outra, no mesmo dia: o erro não é
determinístico, e uma nova regra no prompt reduz a chance, mas não a zera. Para o critério passar, o
título precisa de uma conferência que não dependa do mesmo modelo, ou de um modelo diferente no
verificador (a correção ainda não feita da tabela acima).

## Decisão de 05/12/2026

O projeto fecha com o CA-06.6 como limitação conhecida, medida e explicada aqui. Ficam como próximos
passos:

1. **Conferir o título à parte.** Uma chamada curta compara o título e a linha fina com a manchete da
   fonte, só no modo (pode × fez, projeção × número) e em quem faz e quem recebe. Pegaria os quatro
   ✗ de título da rodada 5; o da PRF, que está no texto, não.
2. **Verificar com outro modelo.** Precisa liberar um segundo modelo no projeto do Groq.
3. **Medir de novo com 20 matérias**, pelas edições reais ou pelo `jornal gerar --ensaio`.

Enquanto isso, o leitor tem duas proteções: cada matéria cita a fonte com o link, e a matéria breve,
que é a maioria quando a base é curta, errou 1 vez em 15.
