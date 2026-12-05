# Roteiro da demonstração (10 minutos)

Passo a passo para apresentar o projeto, com os comandos prontos, o que esperar em cada passo e o
plano B para quando algo falhar. O desenho do roteiro está na [spec 09](specs/09-mvp-e-demo.md).

## Antes de começar (na véspera)

| Item | Como | Conferência |
|---|---|---|
| Docker de pé | `docker compose up -d` | `docker ps` mostra `jornal-postgres` e `jornal-ollama` saudáveis |
| Acervo com 7+ dias | A coleta diária registrada (`scripts/registrar-coleta-diaria.ps1`) ou `jornal coletar` todo dia | `jornal status` mostra o acervo; os relacionados (RF21) dependem dele |
| Chave do chat | `dotnet user-secrets set "Jornal:Ai:Chat:ApiKey" "<chave>" --project src/Jornal.Web` | `jornal status --chat` responde em poucos segundos |
| Modelo liberado no Groq | Em console.groq.com, Settings → Project → Limits, a lista "Allowed Models" precisa incluir `openai/gpt-oss-120b` | `status --chat` sem HTTP 403 `model_permission_blocked_project` |
| Perfil da demo pronto | Onboarding em `/perfil/novo` com as 4 categorias da demo e 2 ou 3 temas | `jornal pauta --apelido demo` mostra uma pauta com material |
| Perfil no ponto de partida | Em `/perfil/editar`, Esportes com prioridade 3. Cada ensaio do feedback deixa em 1 | No `jornal pauta --apelido demo`, as matérias de Esportes mostram "prioridade 3" |
| Plano B gerado | Ver "Plano B" abaixo | Os arquivos existem em `data/demo/` |

Dica de aquecimento: abra o site e rode `jornal comparar-rag --tema "vazamento de dados"` uma vez antes de
entrar, para o Postgres e o Ollama estarem com o cache quente.

## O roteiro

| Tempo | Momento | O que mostrar | Comando ou tela |
|---|---|---|---|
| 0:00 a 1:30 | Problema | Rolagem infinita × um jornal com começo e fim | Slide |
| 1:30 a 3:00 | Arquitetura RAG | Diagrama da [spec 00](specs/00-arquitetura.md): RSS → embeddings → pgvector → LLM restrito aos trechos | Slide |
| 3:00 a 4:00 | Perfil | 4 categorias, temas específicos e auxiliares aceitos | `http://localhost:5204/perfil?apelido=demo` |
| 4:00 a 5:30 | **Edição 1** | A edição pronta, com uma matéria, a fonte e um relacionado | `jornal gerar --apelido demo --sem-coleta --refazer`, depois o PDF em `/edicoes` |
| 5:30 a 7:00 | **Com × sem RAG** | O modelo sozinho (inventa ou diz que não sabe) × o fato de ontem com fonte | `jornal comparar-rag --tema "<tema com notícia do dia>"` |
| 7:00 a 9:00 | **Feedback → edição 2** | Avaliar com "menos futebol, mais cibersegurança", ver as mudanças propostas, confirmar, disparar a edição seguinte | `/edicoes/1/avaliar`, depois `jornal gerar --apelido demo --sem-coleta --data AAAA-MM-DD` |
| 9:00 a 10:00 | Fechamento | Limitações (matéria descartada pelo verificador, RN01) e próximos passos | `/edicoes/2`, "ficaram de fora" |

### Notas de cada momento

**Edição 1.** Gere a edição na véspera e mostre o PDF pronto; ao vivo, só a edição 2. No plano
gratuito do Groq a geração leva de 3 a 5 minutos: o limite é de 8 mil tokens por minuto, e cada
matéria passa pelo redator e pelo verificador. Sem a chave, a edição sai no modo extrativo, com um
aviso no cabeçalho: serve para o plano B, mas a demonstração do redator pede a chave.

**Com × sem RAG.** Use um tema descritivo e que tenha notícia nas últimas 24 horas: confira antes com
`jornal calibrar --tema "..."`. Uma palavra solta pontua baixo no `bge-m3`: "cibersegurança" sozinho
recupera 0 trechos, enquanto "vazamento de dados de investidores" recuperou o caso do FGC com
similaridade 0,71 (ver [calibração](calibracao.md)), mas só enquanto o fato estava na janela. Em
06/11 o mesmo tema já não tinha trecho, e "dólar e Ibovespa" mostrou bem o contraste: sozinho, o
modelo disse que não sabia; com o acervo, resumiu a notícia do G1 do dia, com a fonte. A coluna da
direita lista as fontes a partir do acervo, não do modelo.

**Feedback → edição 2.** Dispare o `gerar` logo depois de confirmar o ajuste e siga para o
fechamento enquanto ele roda; se passar de 5 minutos, abra o PDF do plano B. A diferença visível
está na seção de Esportes: prioridade 1 abre 1 assunto em vez de 2 (regra em
[spec 05](specs/05-recuperacao.md)). Por isso o perfil precisa estar no ponto de partida: com
Esportes já em 1, o validador recusa a mudança ("a prioridade não muda") e a tela não tem nada para
confirmar. "cibersegurança" já é tema do perfil `demo`, com prioridade 5, então "mais
cibersegurança" também não gera ajuste: a mudança visível é a de Esportes. Um tema que ainda não está
no perfil entra a partir da edição seguinte, como manda o RN10.

**Fechamento.** Em `/edicoes/N`, a seção "ficaram de fora" lista o que o verificador ou o limite de
páginas cortou e o motivo. É a prova do RN01: o sistema prefere omitir a inventar. A limitação que fica é a
do CA-06.6: na [conferência](conferencia-das-materias.md) das edições de 23 e 24/11, 5 de 23
matérias tinham um fato errado, quase todos no título (eram 7 de 14 com os prompts v2).

## Plano B

Gerado na véspera, nesta pasta (o git ignora `data/demo/`):

| Arquivo | Para quê | Como gerar |
|---|---|---|
| `data/demo/edicao-1.pdf` e `edicao-2.pdf` | Mostrar as edições se a geração falhar | Copiar de `data/edicoes/demo/` depois de `jornal gerar` |
| `data/demo/acervo.dump` | Restaurar o banco se o Postgres der problema | `docker exec jornal-postgres pg_dump -U jornal -d jornal -Fc > data/demo/acervo.dump` |
| Vídeo de 2 a 3 minutos do passo "feedback → edição 2" | Se tudo falhar | Gravar a tela uma vez, ensaiando |

Restaurar o banco:

```bash
docker exec -i jornal-postgres pg_restore -U jornal -d jornal --clean < data/demo/acervo.dump
```

### Se o chat ficar lento ou fora do ar

O sistema nunca deixa de gerar a edição por causa do chat:

- **Sem chave ou com o Groq fora:** a edição sai no modo extrativo e o feedback é interpretado por regras
  locais. Tudo funciona, só sem a redação.
- **Sem rede na apresentação:** troque `Jornal:Ai:Chat` no `appsettings.json` para o Ollama local
  (`Provider` `Ollama`, `Model` `qwen2.5:7b-instruct`, `Endpoint` `http://localhost:11434`) e **aqueça o
  modelo antes**: a primeira carga em CPU passa de 5 minutos.

## Checklist do dia

- [ ] `docker ps` com Postgres e Ollama saudáveis
- [ ] `jornal status --chat` responde
- [ ] `jornal pauta --apelido demo` tem material
- [ ] Esportes com prioridade 3 no perfil `demo` (o ensaio deixa em 1)
- [ ] Site aberto em `http://localhost:5204`, perfil `demo` carregado
- [ ] PDFs do plano B em `data/demo/`
- [ ] Vídeo do plano B à mão
- [ ] Impressão em preto e branco, frente e verso, conferida (CA-07.5)
