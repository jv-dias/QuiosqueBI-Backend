namespace QuiosqueBI.API.Models;

public record RegisterDto(string Nome, string Sobrenome, string Email, string Password);

public record LoginDto(string Email, string Password);

public enum TipoErroAutenticacao
{
    Nenhum,
    Conflito,
    Validacao,
    CredenciaisInvalidas
}

public record ResultadoAutenticacaoDto(
    bool Sucesso,
    string? Mensagem = null,
    string? Token = null,
    TipoErroAutenticacao TipoErro = TipoErroAutenticacao.Nenhum,
    IEnumerable<object>? Erros = null
);
