using System.Text.Json.Serialization;

namespace QuiosqueBI.API.Models;

// Representa a sugestão de análise retornada pela IA com índices das colunas
public class AnaliseSugerida
{
    public string? titulo_grafico { get; set; }
    public string? tipo_grafico { get; set; }
    public int? indice_dimensao { get; set; }
    public int indice_metrica { get; set; }
}

// Representa o resultado final de um gráfico enviado ao front-end
public class ResultadoGrafico
{
    public string? Titulo { get; set; }
    public string? TipoGrafico { get; set; }
    public IEnumerable<object>? Dados { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public object? Metadados { get; set; }
}
