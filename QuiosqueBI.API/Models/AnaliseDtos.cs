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
