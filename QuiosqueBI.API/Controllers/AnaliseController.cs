using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuiosqueBI.API.Models;
using QuiosqueBI.API.Services.Analise;

namespace QuiosqueBI.API.Controllers;

[Authorize]
[ApiController]
[Route("api/[controller]")]
public class AnaliseController : ControllerBase
{
    private const long TamanhoMaximoArquivoBytes = 20 * 1024 * 1024; // 20 MB
    private static readonly string[] ExtensoesPermitidas = { ".csv", ".xlsx" };

    private readonly IAnaliseOrquestradorService _orquestradorService;
    private readonly ILogger<AnaliseController> _logger;

    public AnaliseController(
        IAnaliseOrquestradorService orquestradorService,
        ILogger<AnaliseController> logger)
    {
        _orquestradorService = orquestradorService;
        _logger = logger;
    }

    [HttpPost("upload")]
    [RequestSizeLimit(TamanhoMaximoArquivoBytes)]
    public async Task<IActionResult> Upload(IFormFile arquivo, [FromForm] string contexto)
    {
        if (arquivo == null || arquivo.Length == 0)
        {
            return BadRequest(new { Message = "Envie um arquivo CSV ou XLSX não vazio." });
        }

        if (arquivo.Length > TamanhoMaximoArquivoBytes)
        {
            return BadRequest(new { Message = "O arquivo excede o limite máximo permitido de 20 MB." });
        }

        var extensao = Path.GetExtension(arquivo.FileName).ToLowerInvariant();
        if (!ExtensoesPermitidas.Contains(extensao))
        {
            return BadRequest(new { Message = "Formato de arquivo inválido. Envie apenas arquivos .csv ou .xlsx." });
        }

        if (string.IsNullOrWhiteSpace(contexto))
        {
            return BadRequest(new { Message = "Informe o objetivo de negócio da análise." });
        }

        try
        {
            var resultados = await _orquestradorService.ExecutarAnaliseCompletaAsync(arquivo, contexto.Trim(), User);
            return Ok(new ResultadoAnaliseDto(resultados));
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(new { Message = "Usuário não autenticado." });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { Message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro interno ao executar análise para o arquivo {FileName}.", arquivo.FileName);
            return StatusCode(500, new { Message = "Ocorreu um erro interno ao processar a análise." });
        }
    }

    [HttpGet("historico")]
    public async Task<IActionResult> ListarHistorico()
    {
        try
        {
            var historico = await _orquestradorService.ListarHistoricoAsync(User);
            return Ok(historico);
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(new { Message = "Usuário não autenticado." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro interno ao listar histórico de análises.");
            return StatusCode(500, new { Message = "Ocorreu um erro interno ao carregar o histórico." });
        }
    }

    [HttpGet("historico/{id}")]
    public async Task<IActionResult> ObterAnalisePorId(int id)
    {
        try
        {
            var analise = await _orquestradorService.ObterAnalisePorIdAsync(id, User);
            if (analise == null)
            {
                return NotFound();
            }

            return Ok(analise);
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized(new { Message = "Usuário não autenticado." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro interno ao obter análise {AnaliseId}.", id);
            return StatusCode(500, new { Message = "Ocorreu um erro interno ao carregar a análise." });
        }
    }
}
