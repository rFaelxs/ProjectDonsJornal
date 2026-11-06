using FluentAssertions;
using Jornal.Core.Comum;
using Jornal.Core.Geracao;
using Jornal.Core.Recuperacao;
using Jornal.Infrastructure.Geracao;
using Jornal.Infrastructure.Ia;
using Jornal.Integration.Tests.Apoio;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Jornal.Integration.Tests;

/// <summary>Redator e verificador da spec 06 com o LLM simulado. Não usa banco.</summary>
public class RedatorLlmTests
{
    private static readonly DateTimeOffset Agora = DateTimeOffset.UtcNow;

    private const string Resumo =
        "O fundo informou que um ataque expôs nomes e telefones de investidores e pediu atenção com golpes.";

    private const string JsonValido = """
        {"titulo": "Ataque ao FGC expõe dados de investidores",
         "linha_fina": "Fundo avisa clientes e recomenda atenção redobrada com golpes.",
         "texto": "Um ataque ao fundo que protege depósitos bancários deixou expostos dados cadastrais de investidores. A instituição comunicou o caso aos clientes e recomendou cuidado com contatos que peçam informações financeiras nos próximos dias.",
         "fontes_usadas": ["t_1"], "relacionados": [], "sem_base": false}
        """;

    private sealed class VerificadorFake(params bool[] vereditos) : IVerificador
    {
        private readonly Queue<bool> _vereditos = new(vereditos);
        public int Chamadas { get; private set; }

        public Task<VerificacaoResultado> VerificarAsync(
            MateriaRascunho materia, IReadOnlyList<TrechoRecuperado> baseDeTrechos, CancellationToken ct)
        {
            Chamadas++;
            var aprovada = _vereditos.Count == 0 || _vereditos.Dequeue();
            return Task.FromResult(new VerificacaoResultado(aprovada, aprovada
                ? []
                : [new Afirmacao("O ataque foi em março", VereditoAfirmacao.NaoSustentada, null)]));
        }
    }

    private static PautaDaEdicao Pauta()
    {
        var trecho = new TrechoRecuperado(Guid.NewGuid(), Guid.NewGuid(), "t_1",
            $"FGC sofre invasão e notifica investidores. {Resumo}", "Tecnoblog", "https://exemplo.test",
            Agora.AddHours(-2), 0.7) { Titulo = "FGC sofre invasão e notifica investidores" };

        var assunto = new Assunto("Destaque", TipoMateria.Principal, Guid.NewGuid(), null, 0.7, 5,
            Profundidade.Normal, [trecho], []);

        return new PautaDaEdicao(Guid.NewGuid(), 1, Agora, [assunto], [], []);
    }

    private static RedatorLlm Redator(IChatClient chat, IVerificador verificador, JornalOptions? opcoes = null) =>
        new(chat, verificador, Options.Create(opcoes ?? new JornalOptions()), NullLogger<RedatorLlm>.Instance);

    private static string UltimaMensagemDoUsuario(ChatFake chat) =>
        chat.Conversas[^1].Last(m => m.Role == ChatRole.User).Text;

    [Fact]
    public async Task Materia_valida_e_aprovada_entra_na_edicao_com_o_prompt_versionado()
    {
        var chat = new ChatFake(JsonValido);
        var verificador = new VerificadorFake(true);

        var rascunho = await Redator(chat, verificador).RedigirAsync(Pauta(), default);

        rascunho.Aprovadas.Should().ContainSingle().Which.Titulo.Should().StartWith("Ataque ao FGC");
        rascunho.Descartadas.Should().BeEmpty();
        rascunho.PromptVersao.Should().Be("manchetes.v1");
        verificador.Chamadas.Should().Be(1);

        var sistema = chat.Conversas[0].First(m => m.Role == ChatRole.System).Text;
        sistema.Should().Contain("EXEMPLOS").And.Contain("Vila Serena", "os exemplos few-shot vão na mensagem de sistema");
        UltimaMensagemDoUsuario(chat).Should().Contain("[t_1] (Tecnoblog,");
    }

    [Fact]
    public async Task CA_06_1_fonte_inventada_volta_para_correcao_e_na_segunda_vez_e_descartada()
    {
        var inventada = JsonValido.Replace("\"t_1\"", "\"t_99\"");
        var chat = new ChatFake(inventada, inventada);

        var rascunho = await Redator(chat, new VerificadorFake()).RedigirAsync(Pauta(), default);

        rascunho.Aprovadas.Should().BeEmpty();
        rascunho.Descartadas.Should().ContainSingle().Which.Item2.Should().Be(MontadorDeEdicao.MotivoValidacao);
        chat.Chamadas.Should().Be(2);
        UltimaMensagemDoUsuario(chat).Should().Contain("ATENÇÃO").And.Contain("t_99");
    }

    [Fact]
    public async Task CA_06_2_reprovada_duas_vezes_pelo_verificador_e_descartada()
    {
        var chat = new ChatFake(JsonValido, JsonValido);
        var verificador = new VerificadorFake(false, false);

        var rascunho = await Redator(chat, verificador).RedigirAsync(Pauta(), default);

        rascunho.Aprovadas.Should().BeEmpty();
        rascunho.Descartadas.Should().ContainSingle().Which.Item2.Should().Be(MontadorDeEdicao.MotivoVerificador);
        verificador.Chamadas.Should().Be(2);
        UltimaMensagemDoUsuario(chat).Should().Contain("NÃO DIGA").And.Contain("O ataque foi em março");
    }

    [Fact]
    public async Task Sem_base_e_descartada_sem_passar_pelo_verificador()
    {
        var verificador = new VerificadorFake();

        var rascunho = await Redator(new ChatFake("""{"sem_base": true}"""), verificador).RedigirAsync(Pauta(), default);

        rascunho.Descartadas.Should().ContainSingle().Which.Item2.Should().Be(MontadorDeEdicao.MotivoSemBase);
        verificador.Chamadas.Should().Be(0);
    }

    [Fact]
    public async Task CA_06_3_trocar_o_arquivo_de_prompt_muda_o_prompt_sem_recompilar()
    {
        var arquivo = Path.Combine(Path.GetTempPath(), $"manchetes-teste-{Guid.NewGuid():N}.md");
        await File.WriteAllTextAsync(arquivo, """
            ---
            id: manchetes-cordel
            versao: 2
            ---
            ## Sistema
            Escreva como um cordelista, mas só com os fatos dos trechos.

            ## Usuário
            {{#trechos}}[{{id}}] {{texto}}
            {{/trechos}}
            """);

        try
        {
            var opcoes = new JornalOptions();
            opcoes.Prompts.Manchetes = arquivo;
            var chat = new ChatFake(JsonValido);

            var rascunho = await Redator(chat, new VerificadorFake(true), opcoes).RedigirAsync(Pauta(), default);

            chat.Conversas[0].First(m => m.Role == ChatRole.System).Text.Should().Contain("cordelista");
            rascunho.PromptVersao.Should().Be("manchetes-cordel.v2");
        }
        finally
        {
            File.Delete(arquivo);
        }
    }

    [Fact]
    public async Task Sem_chave_configurada_a_edicao_sai_no_modo_extrativo()
    {
        var rascunho = await Redator(new ChatIndisponivel("sem chave"), new VerificadorFake()).RedigirAsync(Pauta(), default);

        rascunho.PromptVersao.Should().Be(RedatorExtrativo.PromptVersao);
        rascunho.ModeloChat.Should().Be(RedatorExtrativo.Modelo);
        rascunho.Aprovadas.Should().ContainSingle().Which.Titulo.Should().Be("FGC sofre invasão e notifica investidores");
    }

    [Fact]
    public async Task Chat_fora_do_ar_no_meio_vira_extrativo_so_naquela_materia()
    {
        var chat = new ChatFake(new HttpRequestException("Groq fora do ar"));

        var rascunho = await Redator(chat, new VerificadorFake()).RedigirAsync(Pauta(), default);

        rascunho.Aprovadas.Should().ContainSingle();
        rascunho.ModeloChat.Should().EndWith("+ extrativo em 1");
        rascunho.PromptVersao.Should().Be("manchetes.v1");
    }
}
