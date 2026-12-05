using Jornal.Cli;
using Jornal.Cli.Comandos;
using Jornal.Core.Comum;
using Jornal.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var host = Host.CreateApplicationBuilder(args);

host.Configuration.AddJsonFile(
    Path.Combine(AppContext.BaseDirectory, "appsettings.json"), optional: false, reloadOnChange: false);
host.Configuration.AddUserSecrets(typeof(Argumentos).Assembly, optional: true);
host.Configuration.AddEnvironmentVariables();

if (!args.Contains("--verboso"))
{
    host.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);
    host.Logging.AddFilter("System.Net.Http", LogLevel.Warning);
    host.Logging.AddFilter("Polly", LogLevel.Warning);
    host.Logging.AddFilter("Jornal.Infrastructure", LogLevel.Warning);
}

host.Services.AddOptions<JornalOptions>()
    .Bind(host.Configuration.GetSection(JornalOptions.Secao))
    .ValidateOnStart();
host.Services.AddJornalInfrastructure(host.Configuration);

using var app = host.Build();

using var cancelamento = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancelamento.Cancel();
    Console.Error.WriteLine("\nCancelando...");
};

var argumentos = new Argumentos(args);
var ct = cancelamento.Token;

try
{
    return args.FirstOrDefault() switch
    {
        "migrar" => await ComandoBanco.MigrarAsync(app.Services, ct),
        "status" => await ComandoBanco.StatusAsync(app.Services, argumentos.TemFlag("chat"), ct),
        "seed" => await ComandoSeed.ExecutarAsync(app.Services, argumentos, ct),
        "validar-feeds" => await ComandoValidarFeeds.ExecutarAsync(app.Services, argumentos, ct),
        "validar-url" => await ComandoValidarUrl.ExecutarAsync(app.Services, args, ct),

        "coletar" => await ComandoColetar.ExecutarAsync(app.Services, argumentos, ct),
        "limpar-acervo" => await ComandoLimparAcervo.ExecutarAsync(app.Services, argumentos, ct),
        "pauta" => await ComandoPauta.ExecutarAsync(app.Services, argumentos, ct),
        "calibrar" => await ComandoCalibrar.ExecutarAsync(app.Services, argumentos, ct),
        "regerar-temas" => await RegerarTemasAsync(app.Services, ct),
        "gerar" when argumentos.TemFlag("ensaio") => await ComandoEnsaio.ExecutarAsync(app.Services, argumentos, ct),
        "gerar" => await ComandoGerar.ExecutarAsync(app.Services, argumentos, ct),
        "previa" => await ComandoPrevia.ExecutarAsync(app.Services, argumentos, ct),
        "comparar-rag" => await ComandoCompararRag.ExecutarAsync(app.Services, argumentos, ct),
        "exportar-teste" => await ComandoDadosDoTeste.ExportarAsync(app.Services, argumentos, ct),
        "excluir-usuario" => await ComandoDadosDoTeste.ExcluirAsync(app.Services, argumentos, ct),

        null or "-h" or "--help" or "help" => Ajuda(),
        var desconhecido => Desconhecido(desconhecido)
    };
}
catch (OperationCanceledException)
{
    return 130;
}

static async Task<int> RegerarTemasAsync(IServiceProvider sp, CancellationToken ct)
{
    using var escopo = sp.CreateScope();
    var total = await escopo.ServiceProvider.GetRequiredService<Jornal.Core.Perfis.IPerfilService>().RegerarEmbeddingsAsync(ct);
    Console.WriteLine($"{total} temas com embedding regerado.");
    return 0;
}

static int Ajuda()
{
    Console.WriteLine("""
        jornal — Jornal Personalizado

        Banco:
          migrar                              aplica as migrations pendentes
          status [--chat]                     conexão, migrations, acervo, RN08 e chat

        Catálogo e feeds (M1):
          seed [--arquivo <caminho>]          carrega o catalogo.json no banco
               [--forcar-embeddings]          regera todos os embeddings
          validar-feeds [--categoria <slug>]  testa as URLs dos feeds
                        [--atualizar]         grava o resultado em feed.ativo
          validar-url <url> ...               valida URLs soltas, sem tocar no banco

        Acervo (M2):
          coletar [--sem-indexar]             lê os feeds ativos, normaliza e indexa
          limpar-acervo [--simular] [--amostra N]
                                              tira legenda, chamada e rodapé dos itens antigos

        Perfil e recuperação (M3):
          pauta [--apelido x] [--data AAAA-MM-DD[THH:mm]]  imprime a pauta da edição
          calibrar --tema "..." [--categoria slug] [--horas 24] [--top 20]
                                              os trechos mais próximos, com similaridade
          calibrar --pares [--min 0.75]       pares de fontes diferentes (mesmo fato)
          regerar-temas                       regera o embedding dos temas dos perfis

        Edição (M4 e M5):
          gerar [--apelido x] [--data AAAA-MM-DD] [--sem-coleta] [--refazer]
                                              roda o ciclo e gera o PDF da edição
          gerar --ensaio [--apelido x] [--data ...] [--saida arquivo.md]
                                              redige e verifica sem gravar; relatório em data/ensaios
          previa [--apelido x] [--numero N] [--saida pasta] [--pdf]
                                              grava cada página em PNG; --pdf regrava o PDF

        Teste de usuário (M6):
          exportar-teste [--saida pasta]      CSVs anonimizados (edições, seções, auxiliares, ajustes)
          excluir-usuario <apelido> --confirmar   apaga perfil, avaliações, edições e PDFs

        Demonstração (M7):
          comparar-rag --tema "..." [--horas 24]   o modelo sozinho × com os trechos do acervo, lado a lado
        """);
    return 0;
}

static int Desconhecido(string comando)
{
    Console.Error.WriteLine($"Comando desconhecido: '{comando}'. Use 'jornal --help'.");
    return 64;
}
