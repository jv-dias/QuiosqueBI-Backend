using AwesomeAssertions;
using Microsoft.AspNetCore.Mvc;
using Moq;
using QuiosqueBI.API.Controllers;
using QuiosqueBI.API.Models;
using QuiosqueBI.API.Services;

namespace QuiosqueBI.Tests.Controllers;

public class AuthControllerTests
{
    [Fact]
    public async Task Register_ChamadaValida_DeveRetornarOk200()
    {
        var authServiceMock = new Mock<IAuthService>();
        var model = new RegisterDto("Carlos", "Eduardo", "carlos@email.com", "SenhaForte@123");

        authServiceMock.Setup(s => s.RegisterAsync(model.Nome, model.Sobrenome, model.Email, model.Password))
            .ReturnsAsync(new ResultadoAutenticacaoDto(Sucesso: true, Mensagem: "Usuário criado com sucesso!"));

        var controller = new AuthController(authServiceMock.Object);

        var resultado = await controller.Register(model);

        var okResult = resultado.Should().BeOfType<OkObjectResult>().Subject;
        okResult.StatusCode.Should().Be(200);
        authServiceMock.Verify(s => s.RegisterAsync("Carlos", "Eduardo", "carlos@email.com", "SenhaForte@123"), Times.Once);
    }

    [Fact]
    public async Task Register_ErroValidacao_DeveRetornarBadRequest400()
    {
        var authServiceMock = new Mock<IAuthService>();
        var model = new RegisterDto("Carlos", "Eduardo", "carlos@email.com", "123");

        authServiceMock.Setup(s => s.RegisterAsync(model.Nome, model.Sobrenome, model.Email, model.Password))
            .ReturnsAsync(new ResultadoAutenticacaoDto(
                Sucesso: false,
                Mensagem: "Falha ao criar usuário!",
                TipoErro: TipoErroAutenticacao.Validacao));

        var controller = new AuthController(authServiceMock.Object);

        var resultado = await controller.Register(model);

        resultado.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task Register_Conflito_DeveRetornarConflict409()
    {
        var authServiceMock = new Mock<IAuthService>();
        var model = new RegisterDto("Carlos", "Eduardo", "carlos@email.com", "SenhaForte@123");

        authServiceMock.Setup(s => s.RegisterAsync(model.Nome, model.Sobrenome, model.Email, model.Password))
            .ReturnsAsync(new ResultadoAutenticacaoDto(
                Sucesso: false,
                Mensagem: "Usuário já existe!",
                TipoErro: TipoErroAutenticacao.Conflito));

        var controller = new AuthController(authServiceMock.Object);

        var resultado = await controller.Register(model);

        resultado.Should().BeOfType<ConflictObjectResult>();
    }

    [Fact]
    public async Task Login_ChamadaValida_DeveRetornarOk200ComToken()
    {
        var authServiceMock = new Mock<IAuthService>();
        var model = new LoginDto("carlos@email.com", "SenhaForte@123");

        authServiceMock.Setup(s => s.LoginAsync(model.Email, model.Password))
            .ReturnsAsync(new ResultadoAutenticacaoDto(Sucesso: true, Token: "token-jwt-simulado"));

        var controller = new AuthController(authServiceMock.Object);

        var resultado = await controller.Login(model);

        var okResult = resultado.Should().BeOfType<OkObjectResult>().Subject;
        okResult.StatusCode.Should().Be(200);
        var propToken = okResult.Value!.GetType().GetProperty("token");
        propToken!.GetValue(okResult.Value).Should().Be("token-jwt-simulado");
    }

    [Fact]
    public async Task Login_CredenciaisInvalidas_DeveRetornarUnauthorized401()
    {
        var authServiceMock = new Mock<IAuthService>();
        var model = new LoginDto("carlos@email.com", "errada");

        authServiceMock.Setup(s => s.LoginAsync(model.Email, model.Password))
            .ReturnsAsync(new ResultadoAutenticacaoDto(
                Sucesso: false,
                Mensagem: "Credenciais inválidas.",
                TipoErro: TipoErroAutenticacao.CredenciaisInvalidas));

        var controller = new AuthController(authServiceMock.Object);

        var resultado = await controller.Login(model);

        resultado.Should().BeOfType<UnauthorizedObjectResult>();
    }
}
