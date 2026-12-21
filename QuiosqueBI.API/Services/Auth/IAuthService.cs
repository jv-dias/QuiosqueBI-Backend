using CuiDados.API.Models;

namespace CuiDados.API.Services;

public interface IAuthService
{
    Task<ResultadoAutenticacaoDto> RegisterAsync(string nome, string sobrenome, string email, string password);
    Task<ResultadoAutenticacaoDto> LoginAsync(string email, string password);
}
