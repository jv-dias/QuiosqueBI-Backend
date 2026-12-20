using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using QuiosqueBI.API.Models;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace QuiosqueBI.API.Services;

public class AuthService : IAuthService
{
    private readonly UserManager<IdentityUser> _userManager;
    private readonly IConfiguration _configuration;

    public AuthService(UserManager<IdentityUser> userManager, IConfiguration configuration)
    {
        _userManager = userManager;
        _configuration = configuration;
    }

    public async Task<ResultadoAutenticacaoDto> RegisterAsync(string nome, string sobrenome, string email, string password)
    {
        var userExists = await _userManager.FindByEmailAsync(email);
        if (userExists != null)
        {
            return new ResultadoAutenticacaoDto(
                Sucesso: false,
                Mensagem: "Usuário já existe!",
                TipoErro: TipoErroAutenticacao.Conflito);
        }

        var baseUserName = $"{nome}-{sobrenome}";
        var userName = baseUserName;
        int suffix = 1;

        while (await _userManager.FindByNameAsync(userName) != null)
        {
            userName = $"{baseUserName}{suffix}";
            suffix++;
        }

        var user = new IdentityUser
        {
            Email = email,
            SecurityStamp = Guid.NewGuid().ToString(),
            UserName = userName
        };

        var result = await _userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            return new ResultadoAutenticacaoDto(
                Sucesso: false,
                Mensagem: "Falha ao criar usuário!",
                TipoErro: TipoErroAutenticacao.Validacao,
                Erros: result.Errors);
        }

        await _userManager.AddToRoleAsync(user, "Usuario");

        return new ResultadoAutenticacaoDto(
            Sucesso: true,
            Mensagem: "Usuário criado com sucesso!");
    }

    public async Task<ResultadoAutenticacaoDto> LoginAsync(string email, string password)
    {
        var user = await _userManager.FindByEmailAsync(email);
        if (user != null && await _userManager.CheckPasswordAsync(user, password))
        {
            var token = GerarTokenJwt(user);
            return new ResultadoAutenticacaoDto(Sucesso: true, Token: token);
        }

        return new ResultadoAutenticacaoDto(
            Sucesso: false,
            Mensagem: "Credenciais inválidas.",
            TipoErro: TipoErroAutenticacao.CredenciaisInvalidas);
    }

    private string GerarTokenJwt(IdentityUser user)
    {
        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id),
            new Claim(ClaimTypes.Email, user.Email ?? string.Empty),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Name, user.UserName ?? string.Empty)
        };

        var secretKey = _configuration["Jwt:SecretKey"]
            ?? throw new InvalidOperationException("Chave Jwt:SecretKey não configurada.");
        var authSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));

        var token = new JwtSecurityToken(
            issuer: _configuration["Jwt:Issuer"],
            audience: _configuration["Jwt:Audience"],
            expires: DateTime.UtcNow.AddMinutes(30),
            claims: claims,
            signingCredentials: new SigningCredentials(authSigningKey, SecurityAlgorithms.HmacSha256)
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
