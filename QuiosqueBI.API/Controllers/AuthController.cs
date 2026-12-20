using Microsoft.AspNetCore.Mvc;
using QuiosqueBI.API.Models;
using QuiosqueBI.API.Services;

namespace QuiosqueBI.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;

    public AuthController(IAuthService authService)
    {
        _authService = authService;
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterDto model)
    {
        var resultado = await _authService.RegisterAsync(model.Nome, model.Sobrenome, model.Email, model.Password);
        if (resultado.Sucesso)
        {
            return Ok(new { Message = resultado.Mensagem });
        }

        return resultado.TipoErro switch
        {
            TipoErroAutenticacao.Conflito => Conflict(new { Message = resultado.Mensagem }),
            TipoErroAutenticacao.Validacao => BadRequest(new { Message = resultado.Mensagem, Errors = resultado.Erros }),
            _ => StatusCode(500, new { Message = resultado.Mensagem ?? "Erro ao processar cadastro." })
        };
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginDto model)
    {
        var resultado = await _authService.LoginAsync(model.Email, model.Password);
        if (resultado.Sucesso)
        {
            return Ok(new { token = resultado.Token });
        }

        return Unauthorized(new { Message = resultado.Mensagem ?? "Credenciais inválidas." });
    }
}
