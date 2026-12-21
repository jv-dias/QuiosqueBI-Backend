using CuiDados.API.Models;

namespace CuiDados.API.Services.Analise.Persistencia
{
	public interface IPersistenciaService
	{
		// O método agora espera receber o objeto 'AnaliseSalva' completo
		Task SalvarAnaliseAsync(AnaliseSalva analise);
		Task<List<AnaliseSalva>> ListarHistoricoAsync(string userId);
		Task<AnaliseSalva?> ObterAnalisePorIdAsync(int id, string userId);
	}
}
