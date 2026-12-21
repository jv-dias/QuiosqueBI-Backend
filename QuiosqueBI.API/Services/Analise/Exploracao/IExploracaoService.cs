using CuiDados.API.Models;

namespace CuiDados.API.Services.Analise.Exploracao
{
	public interface IExploracaoService
	{
		// Recebe os dados lidos e o contexto, e retorna os gráficos processados
		Task<List<ResultadoGrafico>> GerarInsightsIniciaisAsync(DadosArquivo.RDadosArquivo dadosDoArquivo, string contexto);
	}
}
