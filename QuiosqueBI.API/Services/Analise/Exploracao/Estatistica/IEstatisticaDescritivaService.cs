using QuiosqueBI.API.Models;

namespace QuiosqueBI.API.Services.Analise.Exploracao.Estatistica;

/// <summary>
/// Contrato do motor estatístico determinístico para cálculo local de BoxPlot, Histograma e Pareto.
/// </summary>
public interface IEstatisticaDescritivaService
{
    /// <summary>
    /// Calcula estatísticas de BoxPlot agrupadas por dimensão categórica.
    /// Retorna null quando houver menos de 2 grupos, mais de 12 grupos ou algum grupo com N menor que 5.
    /// </summary>
    ResultadoBoxPlotDto? CalcularBoxPlot(
        List<dynamic> registros,
        string cabecalhoDimensao,
        string cabecalhoMetrica);

    /// <summary>
    /// Calcula distribuição de frequência univariada (Histograma) com escolha automática do número de bins.
    /// Retorna null quando houver menos de 10 valores válidos ou amplitude nula.
    /// </summary>
    ResultadoHistogramaDto? CalcularHistograma(
        List<dynamic> registros,
        string cabecalhoMetrica);

    /// <summary>
    /// Calcula ranking completo de Pareto em ordem estritamente decrescente (apenas valores positivos),
    /// identificando os itens vitais até cruzar 80% acumulados sem criar categoria sintética "Outros".
    /// Retorna null quando houver menos de 3 categorias positivas válidas.
    /// </summary>
    ResultadoParetoDto? CalcularPareto(
        List<dynamic> registros,
        string cabecalhoDimensao,
        string cabecalhoMetrica);

    /// <summary>
    /// Calcula quantil linear contínuo pelo método Tipo 7 sobre coleção ordenada em ordem crescente.
    /// </summary>
    decimal CalcularQuantilTipo7(IReadOnlyList<decimal> valoresOrdenados, decimal probabilidade);

    /// <summary>
    /// Calcula o desvio padrão amostral (denominador n - 1).
    /// </summary>
    decimal CalcularDesvioPadraoAmostral(IReadOnlyList<decimal> valores, decimal media);
}
