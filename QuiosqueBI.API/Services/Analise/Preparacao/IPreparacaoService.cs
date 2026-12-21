using QuiosqueBI.API.Models;

namespace QuiosqueBI.API.Services.Analise.Preparacao
{
    public interface IPreparacaoService
    {
        /// <summary>
        /// Sanitiza e normaliza os dados brutos lidos do arquivo (cabeçalhos, remoção de linhas vazias e fallbacks).
        /// </summary>
        DadosArquivo.RDadosArquivo PrepararDados(DadosArquivo.RDadosArquivo dadosDoArquivo);

        /// <summary>
        /// Tenta converter um valor (numérico ou textual em pt-BR, en-US, monetário, contábil ou percentual)
        /// para decimal sem imputar zero para células vazias, nulas ou inválidas.
        /// </summary>
        bool TentarConverterParaDecimal(object? valor, out decimal resultado);

        /// <summary>
        /// Converte com resiliência valores em formato de texto (pt-BR, en-US, monetário, contábil, percentual) para decimal,
        /// retornando 0m quando o valor não puder ser interpretado como número.
        /// </summary>
        decimal ConverterParaDecimal(object? valor);
    }
}
