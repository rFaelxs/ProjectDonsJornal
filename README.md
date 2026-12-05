# Jornal Personalizado

Um jornal diário em PDF, de 1 a 2 páginas A4, montado a partir dos interesses de um leitor.
Coleta RSS, indexa em vetores, recupera por similaridade e redige com um LLM restrito aos
trechos recuperados (RAG) — o modelo nunca inventa fato, e cada matéria cita a fonte.

As especificações de implementação estão em [`docs/specs/`](docs/specs/README.md).

## Stack

| Camada | Escolha |
|--------|---------|
| Runtime | .NET 10 |
| Web/UI | ASP.NET Core MVC |
| Banco relacional + vetorial | PostgreSQL 17 + pgvector |
| Acesso a dados | EF Core 10 + Npgsql + Pgvector |
| Embeddings | Ollama `bge-m3` (1024 dims) |
| Chat | API do Groq (`openai/gpt-oss-120b`, formato OpenAI); alternativa local: Ollama `qwen2.5:7b-instruct` |
| PDF | QuestPDF |
| Testes | xUnit + Testcontainers |

## Pré-requisitos

- .NET SDK 10
- Docker Desktop (Postgres e Ollama sobem em container)
- Uma chave de API do Groq (gratuita em https://console.groq.com/keys) para o chat
- ~1,5 GB de disco para o modelo de embeddings do Ollama (+5 GB se quiser o chat local)

## Subir o ambiente

```bash
# 1. Banco e Ollama
docker compose up -d

# 2. Modelos (uma vez; demora, baixa ~5 GB)
docker compose --profile setup run --rm ollama-pull

# 3. Schema do banco
dotnet run --project src/Jornal.Cli -- migrar

# 4. Chave do chat (fica fora do repositório; vale para o Web e o CLI)
dotnet user-secrets set "Jornal:Ai:Chat:ApiKey" "<sua chave do Groq>" --project src/Jornal.Web

# 5. Conferir (--chat faz uma chamada real ao provider)
dotnet run --project src/Jornal.Cli -- status --chat
```

`dotnet ef database update` também funciona, se preferir a ferramenta do EF:

```bash
dotnet dotnet-ef database update --project src/Jornal.Infrastructure --startup-project src/Jornal.Infrastructure
```

## Rodar

```bash
dotnet run --project src/Jornal.Web     # onboarding, perfil, edições, feedback
dotnet run --project src/Jornal.Cli -- --help
```

## Testes

```bash
dotnet test                              # tudo
dotnet test tests/Jornal.Core.Tests      # unitários, sem banco nem LLM
dotnet test tests/Jornal.Integration.Tests   # exige Docker (sobe pgvector via Testcontainers)
```

Os testes de integração sobem um PostgreSQL próprio e descartam no fim. Não tocam no banco de
desenvolvimento.

## Estrutura

```
src/Jornal.Core/             domínio, interfaces, serviços de aplicação — sem I/O
src/Jornal.Infrastructure/   EF Core, pgvector, leitor de feeds, clientes de IA, QuestPDF
src/Jornal.Web/              MVC: Controllers, Views, ViewModels (+ host do agendador no M5)
src/Jornal.Cli/              comandos: migrar, status, seed, coletar, gerar…
prompts/                     templates de prompt versionados (RF28)
data/catalogo.json           categorias, subtemas e feeds candidatos
docs/specs/                  as 10 especificações
docs/codigo.md               guia do código: o que cada parte faz e por quê
docs/demo.md                 roteiro da demonstração e plano B
```

Regra de dependência: `Core` não referencia nada de infraestrutura. `Infrastructure` implementa
as interfaces do `Core`. `Web` e `Cli` são só composição.

## Backup do acervo

O acervo nunca é apagado (RF16) e vive num volume Docker nomeado, que sobrevive a
`docker compose down`. Para um dump manual:

```bash
docker exec jornal-postgres pg_dump -U jornal -d jornal -Fc > data/demo/acervo.dump
docker exec -i jornal-postgres pg_restore -U jornal -d jornal --clean < data/demo/acervo.dump
```

## Marcos

| Marco | Entrega | Situação |
|-------|---------|----------|
| M0 | Solução, docker-compose, EF Core com migrations, testes rodando | ✅ |
| M1 | `catalogo.json` completo, `validar-feeds`, ≥ 2 feeds ativos por categoria da demo | ✅ |
| M2 | `coletar` + indexação + dedup, coleta diária ligada | ✅ |
| M3 | Onboarding web (MVC), `pauta`, calibração dos limiares | ✅ |
| M4 | Prompts v1 a v3, redator + verificador, modo extrativo sem LLM | ✅ com uma limitação conhecida: o CA-06.6 não passa, 5 de 23 matérias com fato errado nas edições de 23 e 24/11, contra 7 de 14 com os prompts v2 ([conferência](docs/conferencia-das-materias.md)) |
| M5 | PDF A4, ciclo agendado, página `/edicoes` | ✅ (falta o teste de impressão, CA-07.5) |
| M6 | Feedback, interpretação, confirmação, histórico | ✅ (interpretador por regras sem LLM; com o chat, o LLM assume) |
| M7 | Demo ensaiada, comparação com e sem RAG, plano B | ✅ ensaio técnico em 05/12 com o chat, do começo ao fim do [roteiro](docs/demo.md); plano B renovado (falta só gravar o vídeo narrado) |

O caminho crítico é o **M2 cedo**: sem dias de acervo acumulado não existe demonstração de
conteúdos relacionados (RF21).

## Perfil e pauta (M3)

O onboarding fica em `http://localhost:5204/perfil/novo` (`dotnet run --project src/Jornal.Web`).
Depois de salvar um perfil, a pauta que a edição usaria sai no terminal:

```bash
dotnet run --project src/Jornal.Cli -- pauta --apelido demo
dotnet run --project src/Jornal.Cli -- pauta --data 2026-11-06
dotnet run --project src/Jornal.Cli -- calibrar --tema "concurso do Banco Central"
dotnet run --project src/Jornal.Cli -- calibrar --pares
```

A edição em si (redação, PDF e agendamento no horário do perfil) entra no M4 e no M5. Os limiares
em uso e a justificativa de cada um estão em [`docs/calibracao.md`](docs/calibracao.md).

O chat roda na API do Groq. Para usar o modelo local, troque `Jornal:Ai:Chat` no `appsettings.json`
(`Provider` `Ollama`, `Model` `qwen2.5:7b-instruct`, `Endpoint` `http://localhost:11434`). Em
máquina sem GPU, a primeira chamada ao modelo local pode levar vários minutos (4,7 GB); quente, a
extração de temas leva de 30 a 60 s.

## Edição diária (M4 e M5)

Com o site rodando (`dotnet run --project src/Jornal.Web`), o agendador gera a edição de cada
perfil no horário dele. Se o site subir depois do horário, gera na hora, no mesmo dia. As edições
ficam em `data/edicoes/{apelido}/` e na página `http://localhost:5204/edicoes`.

Pelo terminal:

```bash
dotnet run --project src/Jornal.Cli -- gerar --apelido demo
dotnet run --project src/Jornal.Cli -- gerar --apelido demo --sem-coleta --refazer
dotnet run --project src/Jornal.Cli -- gerar --apelido demo --data 2026-11-07
dotnet run --project src/Jornal.Cli -- previa --apelido demo --numero 1   # cada página em PNG, ao lado do PDF
dotnet run --project src/Jornal.Cli -- gerar --ensaio --apelido demo      # redige e verifica sem gravar; relatório em data/ensaios
dotnet run --project src/Jornal.Cli -- limpar-acervo --simular            # legenda, chamada e rodapé que a coleta antiga deixou
```

Sem a chave do chat, a edição sai no **modo extrativo**: manchete e começo do resumo de cada
veículo, com a fonte citada e um aviso no cabeçalho. Com a chave, o redator e o verificador
(spec 06) assumem sozinhos.

## Coleta diária (M2)

O acervo precisa acumular dias antes da apresentação: os conteúdos relacionados (RF21) olham
30 dias para trás. Para ligar a coleta diária no Agendador de Tarefas do Windows:

```powershell
.\scripts\registrar-coleta-diaria.ps1              # todos os dias às 05:30
.\scripts\registrar-coleta-diaria.ps1 -Horario 04:00
.\scripts\registrar-coleta-diaria.ps1 -Remover
```

O script publica o CLI em `artifacts/cli` e registra a tarefa apontando para lá — mais rápido
que `dotnet run`, que recompila a cada execução. A tarefa precisa do Postgres e do Ollama de pé.
