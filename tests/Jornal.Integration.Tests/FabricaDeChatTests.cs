using FluentAssertions;
using Jornal.Infrastructure.Ia;
using Microsoft.Extensions.AI;
using OllamaSharp;

namespace Jornal.Integration.Tests;

/// <summary>Troca de provider de chat só por configuração (spec 00). Não faz chamada de rede.</summary>
public class FabricaDeChatTests
{
    private static Jornal.Core.Comum.ChatOptions Opcoes(
        string provider, string? chave = null, string endpoint = "https://api.groq.com/openai/v1") => new()
    {
        Provider = provider,
        Model = "llama-3.3-70b-versatile",
        Endpoint = endpoint,
        ApiKey = chave
    };

    [Fact]
    public void Ollama_cria_o_cliente_local()
    {
        FabricaDeChat.Criar(Opcoes(FabricaDeChat.Ollama, endpoint: "http://localhost:11434"))
            .Should().BeOfType<OllamaApiClient>();
    }

    [Fact]
    public void OpenAICompatible_com_chave_usa_o_endpoint_e_o_modelo_configurados()
    {
        var chat = FabricaDeChat.Criar(Opcoes(FabricaDeChat.OpenAICompatible, "chave-de-teste"));

        var metadados = chat.GetService<ChatClientMetadata>();
        metadados.Should().NotBeNull();
        metadados!.DefaultModelId.Should().Be("llama-3.3-70b-versatile");
        metadados.ProviderUri!.Host.Should().Be("api.groq.com");
    }

    [Fact]
    public async Task OpenAICompatible_sem_chave_nao_derruba_a_partida_e_explica_o_que_falta()
    {
        var chat = FabricaDeChat.Criar(Opcoes(FabricaDeChat.OpenAICompatible));

        chat.Should().BeOfType<ChatIndisponivel>();
        var acao = () => chat.GetResponseAsync("oi");
        (await acao.Should().ThrowAsync<InvalidOperationException>())
            .Which.Message.Should().Contain("user-secrets").And.Contain("Jornal:Ai:Chat:ApiKey");
    }

    [Fact]
    public void Provider_desconhecido_falha_com_os_nomes_validos()
    {
        var acao = () => FabricaDeChat.Criar(Opcoes("Groq"));
        acao.Should().Throw<NotSupportedException>().WithMessage("*Ollama*OpenAICompatible*");
    }
}
