namespace CuiDados.API.Models;

public class DadosArquivo
{
    public record RDadosArquivo(string[] Headers, IEnumerable<dynamic> Records);
}