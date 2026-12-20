using CsvHelper;
using CsvHelper.Configuration;
using ExcelDataReader;
using QuiosqueBI.API.Models;
using System.Dynamic;
using System.Globalization;

namespace QuiosqueBI.API.Services.Analise.Coleta;

public class ColetaService : IColetaService
{
    public async Task<DadosArquivo.RDadosArquivo> LerDadosDoArquivoAsync(IFormFile arquivo)
    {
        if (arquivo == null || arquivo.Length == 0)
        {
            throw new ArgumentException("O arquivo enviado está vazio ou ausente.");
        }

        await using var stream = arquivo.OpenReadStream();
        var extensao = Path.GetExtension(arquivo.FileName).ToLowerInvariant();

        if (extensao == ".xlsx")
        {
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
            using var reader = ExcelReaderFactory.CreateReader(stream);

            if (!reader.Read())
            {
                return new DadosArquivo.RDadosArquivo(Array.Empty<string>(), new List<dynamic>());
            }

            var headerList = new List<string>();
            for (int i = 0; i < reader.FieldCount; i++)
            {
                headerList.Add(reader.GetValue(i)?.ToString() ?? string.Empty);
            }

            var headers = headerList.ToArray();
            var records = LerLinhasExcel(reader, headers).ToList();

            return new DadosArquivo.RDadosArquivo(headers, records);
        }

        if (extensao == ".csv")
        {
            using var reader = new StreamReader(stream);
            var primeiraLinha = await reader.ReadLineAsync();
            if (string.IsNullOrWhiteSpace(primeiraLinha))
            {
                return new DadosArquivo.RDadosArquivo(Array.Empty<string>(), new List<dynamic>());
            }

            var delimitador = DetectarDelimitadorCsv(primeiraLinha);
            stream.Position = 0;
            using var readerCompleto = new StreamReader(stream, leaveOpen: true);

            var config = new CsvConfiguration(new CultureInfo("pt-BR"))
            {
                Delimiter = delimitador,
                BadDataFound = null
            };
            using var csv = new CsvReader(readerCompleto, config);

            if (!csv.Read() || !csv.ReadHeader())
            {
                return new DadosArquivo.RDadosArquivo(Array.Empty<string>(), new List<dynamic>());
            }

            var headers = csv.HeaderRecord ?? Array.Empty<string>();
            var records = csv.GetRecords<dynamic>().ToList();
            return new DadosArquivo.RDadosArquivo(headers, records);
        }

        throw new ArgumentException($"Extensão '{extensao}' não suportada. Envie apenas arquivos .csv ou .xlsx.");
    }

    private static string DetectarDelimitadorCsv(string primeiraLinha)
    {
        var qtdPontoVirgula = primeiraLinha.Count(c => c == ';');
        var qtdVirgula = primeiraLinha.Count(c => c == ',');
        return qtdPontoVirgula > qtdVirgula ? ";" : ",";
    }

    private static IEnumerable<dynamic> LerLinhasExcel(IExcelDataReader reader, string[] headers)
    {
        while (reader.Read())
        {
            var expando = new ExpandoObject() as IDictionary<string, object>;
            for (int i = 0; i < headers.Length; i++)
            {
                expando[headers[i]] = reader.GetValue(i);
            }
            yield return expando;
        }
    }
}
