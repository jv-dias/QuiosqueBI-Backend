using QuiosqueBI.API.Models;
using QuiosqueBI.API.Services.Analise.Coleta;
using QuiosqueBI.API.Services.Analise.Exploracao;
using QuiosqueBI.API.Services.Analise.Persistencia;
using QuiosqueBI.API.Services.Analise.Preparacao;
using System.Security.Claims;
using System.Text.Json;

namespace QuiosqueBI.API.Services.Analise;

public class AnaliseOrquestradorService : IAnaliseOrquestradorService
{
    private readonly IColetaService _coletaService;
    private readonly IPreparacaoService _preparacaoService;
    private readonly IExploracaoService _exploracaoService;
    private readonly IPersistenciaService _persistenciaService;

    public AnaliseOrquestradorService(
        IColetaService coletaService,
        IPreparacaoService preparacaoService,
        IExploracaoService exploracaoService,
        IPersistenciaService persistenciaService)
    {
        _coletaService = coletaService;
        _preparacaoService = preparacaoService;
        _exploracaoService = exploracaoService;
        _persistenciaService = persistenciaService;
    }

    public async Task<List<ResultadoGrafico>> ExecutarAnaliseCompletaAsync(IFormFile arquivo, string contexto, ClaimsPrincipal user)
    {
        var userId = ObterUserId(user);

        var dadosDoArquivo = await _coletaService.LerDadosDoArquivoAsync(arquivo);
        var dadosSanitizados = _preparacaoService.PrepararDados(dadosDoArquivo);
        var resultados = await _exploracaoService.GerarInsightsIniciaisAsync(dadosSanitizados, contexto);

        if (resultados.Any())
        {
            var analiseParaSalvar = new AnaliseSalva
            {
                Contexto = contexto,
                DataCriacao = DateTime.UtcNow,
                ResultadosJson = JsonSerializer.Serialize(resultados),
                UserId = userId
            };
            await _persistenciaService.SalvarAnaliseAsync(analiseParaSalvar);
        }

        return resultados;
    }

    public async Task<List<AnaliseSalvaResumoDto>> ListarHistoricoAsync(ClaimsPrincipal user)
    {
        var userId = ObterUserId(user);
        var historico = await _persistenciaService.ListarHistoricoAsync(userId);

        return historico
            .Select(a => new AnaliseSalvaResumoDto(a.Id, a.Contexto, a.DataCriacao, a.ResultadosJson))
            .ToList();
    }

    public async Task<AnaliseSalvaResumoDto?> ObterAnalisePorIdAsync(int id, ClaimsPrincipal user)
    {
        var userId = ObterUserId(user);
        var analise = await _persistenciaService.ObterAnalisePorIdAsync(id, userId);

        return analise == null
            ? null
            : new AnaliseSalvaResumoDto(analise.Id, analise.Contexto, analise.DataCriacao, analise.ResultadosJson);
    }

    private static string ObterUserId(ClaimsPrincipal user)
    {
        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
        {
            throw new UnauthorizedAccessException("Usuário não autenticado.");
        }

        return userId;
    }
}
