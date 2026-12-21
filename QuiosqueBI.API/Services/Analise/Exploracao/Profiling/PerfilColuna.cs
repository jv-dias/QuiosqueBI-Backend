namespace QuiosqueBI.API.Services.Analise.Exploracao.Profiling
{
    /// <summary>
    /// Metadados descritivos, classificação semântica e lista fechada de gráficos elegíveis de uma coluna tabular.
    /// </summary>
    public record PerfilColuna(
        int Indice,
        string Nome,
        TipoSemanticoColuna TipoSemantico,
        int CardinalidadeAmostra,
        double TaxaUnicidade,
        List<string> ExemplosAmostra,
        bool EhMetricaSugerida,
        bool EhDimensaoSugerida,
        int CardinalidadePopulacao = 0,
        List<string>? GraficosElegiveis = null
    );
}
