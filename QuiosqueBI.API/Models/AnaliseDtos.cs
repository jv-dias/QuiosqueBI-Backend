namespace QuiosqueBI.API.Models;

public record AnaliseSalvaResumoDto(
    int Id,
    string Contexto,
    DateTime DataCriacao,
    string ResultadosJson
);

public record ResultadoAnaliseDto(
    List<ResultadoGrafico> Resultados
);

public record ItemGraficoDto(
    object Categoria,
    decimal Valor
);

public record ItemBoxPlotDto(
    string Categoria,
    int N,
    decimal BigodeInferior,
    decimal Q1,
    decimal Mediana,
    decimal Q3,
    decimal BigodeSuperior,
    decimal Media,
    decimal DesvioPadrao,
    decimal Iqr,
    decimal MinimoAbsoluto,
    decimal MaximoAbsoluto,
    List<decimal> OutliersModerados,
    List<decimal> OutliersExtremos
);

public record MetadadosBoxPlotDto(
    int TotalObservacoes,
    int TotalGrupos,
    int TotalOutliersModerados,
    int TotalOutliersExtremos,
    string MetodoQuantil,
    string MetodoBigodes
);

public record ResultadoBoxPlotDto(
    List<ItemBoxPlotDto> Grupos,
    MetadadosBoxPlotDto Metadados
);

public record BinHistogramaDto(
    decimal LimiteInferior,
    decimal LimiteSuperior,
    string Rotulo,
    int Frequencia,
    decimal Percentual
);

public record MetadadosHistogramaDto(
    int N,
    decimal Media,
    decimal Mediana,
    decimal DesvioPadrao,
    decimal Iqr,
    decimal Minimo,
    decimal Maximo,
    int QuantidadeBins,
    decimal LarguraBin,
    string RegraUtilizada
);

public record ResultadoHistogramaDto(
    List<BinHistogramaDto> Bins,
    MetadadosHistogramaDto Metadados
);

public record ItemParetoDto(
    string Categoria,
    decimal Valor,
    decimal PercentualIndividual,
    decimal PercentualAcumulado,
    bool EhVital80
);

public record MetadadosParetoDto(
    decimal TotalGeral,
    int TotalCategorias,
    int QuantidadeVitais80,
    decimal PercentualCategoriasVitais,
    decimal ValorVitais80,
    decimal PercentualValorVitais80,
    int QuantidadeRestantes,
    decimal ValorRestantes,
    decimal PercentualValorRestantes,
    int IndiceCorte80
);

public record ResultadoParetoDto(
    List<ItemParetoDto> Itens,
    MetadadosParetoDto Metadados
);
