using QuiosqueBI.API.Models;

namespace QuiosqueBI.API.Services;

public interface IAuthService
{
    Task<ResultadoAutenticacaoDto> RegisterAsync(string nome, string sobrenome, string email, string password);
    Task<ResultadoAutenticacaoDto> LoginAsync(string email, string password);
}
