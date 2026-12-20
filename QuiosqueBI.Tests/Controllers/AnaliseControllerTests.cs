using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using QuiosqueBI.API.Controllers;
using QuiosqueBI.API.Models;
using QuiosqueBI.API.Services.Analise;
using System.Security.Claims;

namespace QuiosqueBI.Tests.Controllers;

public class AnaliseControllerTests
{
    private static ClaimsPrincipal CriarClaimsPrincipalUsuario(string userId = "user-guid-123")
    {
        return new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId),
            new Claim(ClaimTypes.Name, "Usuario-Teste")
        }, "TestAuthType"));
    }

    private static IFormFile CriarArquivoMock(string nomeArquivo = "vendas.csv", long tamanhoBytes = 128)
    {
        var mock = new Mock<IFormFile>();
        mock.Setup(f => f.FileName).Returns(nomeArquivo);
        mock.Setup(f => f.Length).Returns(tamanhoBytes);
        return mock.Object;
    }

    private static AnaliseController CriarControllerComUsuario(
        Mock<IAnaliseOrquestradorService> orquestradorMock,
        ClaimsPrincipal? user = null)
    {
        var usuario = user ?? CriarClaimsPrincipalUsuario();
        return new AnaliseController(orquestradorMock.Object, NullLogger<AnaliseController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = usuario }
            }
        };
    }

    [Fact]
    public async Task Upload_Sucesso_DeveRetornarOk200ComDtoResultados()
    {
        var orquestradorMock = new Mock<IAnaliseOrquestradorService>();
        var arquivo = CriarArquivoMock("vendas.csv", 1024);
        var contexto = "Análise de vendas";

        var listaResultados = new List<ResultadoGrafico>
        {
            new() { Titulo = "Vendas por Categoria", TipoGrafico = "pizza", Dados = new List<object>() }
        };

        orquestradorMock.Setup(o => o.ExecutarAnaliseCompletaAsync(
                arquivo, contexto, It.IsAny<ClaimsPrincipal>()))
            .ReturnsAsync(listaResultados);

        var controller = CriarControllerComUsuario(orquestradorMock);

        var resultado = await controller.Upload(arquivo, contexto);

        var okResult = resultado.Should().BeOfType<OkObjectResult>().Subject;
        var dto = okResult.Value.Should().BeOfType<ResultadoAnaliseDto>().Subject;
        dto.Resultados.Should().HaveCount(1);
        dto.Resultados[0].Titulo.Should().Be("Vendas por Categoria");
    }

    [Theory]
    [InlineData("script.exe", 100)]
    [InlineData("dados.txt", 100)]
    [InlineData("vazio.csv", 0)]
    [InlineData("gigante.csv", 21 * 1024 * 1024)]
    public async Task Upload_ArquivoInvalido_DeveRetornarBadRequest400(string nomeArquivo, long tamanhoBytes)
    {
        var orquestradorMock = new Mock<IAnaliseOrquestradorService>();
        var arquivo = CriarArquivoMock(nomeArquivo, tamanhoBytes);
        var controller = CriarControllerComUsuario(orquestradorMock);

        var resultado = await controller.Upload(arquivo, "Contexto válido");

        resultado.Should().BeOfType<BadRequestObjectResult>();
        orquestradorMock.Verify(o => o.ExecutarAnaliseCompletaAsync(
            It.IsAny<IFormFile>(), It.IsAny<string>(), It.IsAny<ClaimsPrincipal>()), Times.Never);
    }

    [Fact]
    public async Task Upload_ExcecaoInterna_DeveRetornarStatus500SemExporMensagemInterna()
    {
        var orquestradorMock = new Mock<IAnaliseOrquestradorService>();
        var arquivo = CriarArquivoMock("vendas.csv", 256);

        orquestradorMock.Setup(o => o.ExecutarAnaliseCompletaAsync(
                It.IsAny<IFormFile>(), It.IsAny<string>(), It.IsAny<ClaimsPrincipal>()))
            .ThrowsAsync(new InvalidOperationException("Detalhe sensível interno"));

        var controller = CriarControllerComUsuario(orquestradorMock);

        var resultado = await controller.Upload(arquivo, "Contexto");

        var statusResult = resultado.Should().BeOfType<ObjectResult>().Subject;
        statusResult.StatusCode.Should().Be(500);
        statusResult.Value!.ToString().Should().NotContain("Detalhe sensível interno");
    }

    [Fact]
    public async Task Upload_NaoAutenticado_DeveRetornarUnauthorized401()
    {
        var orquestradorMock = new Mock<IAnaliseOrquestradorService>();
        var arquivo = CriarArquivoMock("vendas.csv", 256);

        orquestradorMock.Setup(o => o.ExecutarAnaliseCompletaAsync(
                It.IsAny<IFormFile>(), It.IsAny<string>(), It.IsAny<ClaimsPrincipal>()))
            .ThrowsAsync(new UnauthorizedAccessException("Usuário não autenticado."));

        var controller = CriarControllerComUsuario(orquestradorMock);

        var resultado = await controller.Upload(arquivo, "Contexto");

        resultado.Should().BeOfType<UnauthorizedObjectResult>();
    }

    [Fact]
    public async Task ListarHistorico_Sucesso_DeveRetornarOk200ComListaDtos()
    {
        var orquestradorMock = new Mock<IAnaliseOrquestradorService>();
        var historicoEsperado = new List<AnaliseSalvaResumoDto>
        {
            new(1, "Análise 1", DateTime.UtcNow, "[]"),
            new(2, "Análise 2", DateTime.UtcNow, "[]")
        };

        orquestradorMock.Setup(o => o.ListarHistoricoAsync(It.IsAny<ClaimsPrincipal>()))
            .ReturnsAsync(historicoEsperado);

        var controller = CriarControllerComUsuario(orquestradorMock);

        var resultado = await controller.ListarHistorico();

        var okResult = resultado.Should().BeOfType<OkObjectResult>().Subject;
        var listaRetornada = okResult.Value.Should().BeAssignableTo<List<AnaliseSalvaResumoDto>>().Subject;
        listaRetornada.Should().HaveCount(2);
        listaRetornada[0].Contexto.Should().Be("Análise 1");
    }

    [Fact]
    public async Task ListarHistorico_ExcecaoInterna_DeveRetornarStatus500()
    {
        var orquestradorMock = new Mock<IAnaliseOrquestradorService>();
        orquestradorMock.Setup(o => o.ListarHistoricoAsync(It.IsAny<ClaimsPrincipal>()))
            .ThrowsAsync(new Exception("Falha de conexão com PostgreSQL"));

        var controller = CriarControllerComUsuario(orquestradorMock);

        var resultado = await controller.ListarHistorico();

        var statusResult = resultado.Should().BeOfType<ObjectResult>().Subject;
        statusResult.StatusCode.Should().Be(500);
        statusResult.Value!.ToString().Should().NotContain("PostgreSQL");
    }

    [Fact]
    public async Task ObterAnalisePorId_AnaliseExistente_DeveRetornarOk200ComDto()
    {
        var orquestradorMock = new Mock<IAnaliseOrquestradorService>();
        var analiseEsperada = new AnaliseSalvaResumoDto(42, "Relatório de Q3", DateTime.UtcNow, "{}");

        orquestradorMock.Setup(o => o.ObterAnalisePorIdAsync(42, It.IsAny<ClaimsPrincipal>()))
            .ReturnsAsync(analiseEsperada);

        var controller = CriarControllerComUsuario(orquestradorMock);

        var resultado = await controller.ObterAnalisePorId(42);

        var okResult = resultado.Should().BeOfType<OkObjectResult>().Subject;
        var analiseRetornada = okResult.Value.Should().BeOfType<AnaliseSalvaResumoDto>().Subject;
        analiseRetornada.Id.Should().Be(42);
        analiseRetornada.Contexto.Should().Be("Relatório de Q3");
    }

    [Fact]
    public async Task ObterAnalisePorId_AnaliseInexistente_DeveRetornarNotFound404()
    {
        var orquestradorMock = new Mock<IAnaliseOrquestradorService>();
        orquestradorMock.Setup(o => o.ObterAnalisePorIdAsync(999, It.IsAny<ClaimsPrincipal>()))
            .ReturnsAsync((AnaliseSalvaResumoDto?)null);

        var controller = CriarControllerComUsuario(orquestradorMock);

        var resultado = await controller.ObterAnalisePorId(999);

        resultado.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task ObterAnalisePorId_ExcecaoInterna_DeveRetornarStatus500()
    {
        var orquestradorMock = new Mock<IAnaliseOrquestradorService>();
        orquestradorMock.Setup(o => o.ObterAnalisePorIdAsync(42, It.IsAny<ClaimsPrincipal>()))
            .ThrowsAsync(new Exception("Erro de I/O"));

        var controller = CriarControllerComUsuario(orquestradorMock);

        var resultado = await controller.ObterAnalisePorId(42);

        var statusResult = resultado.Should().BeOfType<ObjectResult>().Subject;
        statusResult.StatusCode.Should().Be(500);
        statusResult.Value!.ToString().Should().NotContain("Erro de I/O");
    }
}
