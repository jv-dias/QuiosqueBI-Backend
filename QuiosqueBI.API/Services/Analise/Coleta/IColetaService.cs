using CuiDados.API.Models;

namespace CuiDados.API.Services.Analise.Coleta
{
	public interface IColetaService
	{
		// Este método recebe o ficheiro e retorna os dados lidos (cabeçalhos e registos)
		Task<DadosArquivo.RDadosArquivo> LerDadosDoArquivoAsync(IFormFile arquivo);
	}
}
