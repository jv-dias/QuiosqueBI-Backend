using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mscc.GenerativeAI;
using QuiosqueBI.API.Models;
using QuiosqueBI.API.Services.Analise.Exploracao.Profiling;
using QuiosqueBI.API.Services.Analise.Preparacao;

namespace QuiosqueBI.API.Services.Analise.Exploracao;

public class ExploracaoService : IExploracaoService
{
    private const int LimiteMaximoSugestoes = 10;
    private const int LimiteTopCategorias = 7;
    private const int LimiteDiasAntesAgruparPorMes = 31;
    private const string ModeloGemini = "gemini-3.5-flash-lite";
    private static readonly CultureInfo CulturaPtBr = new("pt-BR");

    private readonly IConfiguration _configuration;
    private readonly IPreparacaoService _preparacaoService;
    private readonly IProfilingService _profilingService;

    public ExploracaoService(
        IConfiguration configuration,
        IPreparacaoService preparacaoService,
        IProfilingService profilingService)
    {
        _configuration = configuration;
        _preparacaoService = preparacaoService;
        _profilingService = profilingService;
    }

    public async Task<List<ResultadoGrafico>> GerarInsightsIniciaisAsync(DadosArquivo.RDadosArquivo dadosDoArquivo, string contexto)
    {
        var perfilColunas = _profilingService.AnalisarColunas(dadosDoArquivo);

        var planoDeAnalise = await ObterPlanoDeAnaliseAsync(dadosDoArquivo.Headers, perfilColunas, contexto);
        var resultadosFinais = new List<ResultadoGrafico>();

        if (planoDeAnalise != null)
        {
            var recordsList = dadosDoArquivo.Records.ToList();
            var perfisPorIndice = perfilColunas.ToDictionary(p => p.Indice);

            foreach (var analise in planoDeAnalise)
            {
                var cabecalhoDimensaoReal = dadosDoArquivo.Headers[analise.indice_dimensao];
                var cabecalhoMetricaReal = dadosDoArquivo.Headers[analise.indice_metrica];

                var ehDimensaoTemporal =
                    (perfisPorIndice.TryGetValue(analise.indice_dimensao, out var perfilDimensao) &&
                     perfilDimensao.TipoSemantico == TipoSemanticoColuna.DataTemporal) ||
                    cabecalhoDimensaoReal.ToLowerInvariant().Contains("data");

                var dadosConsolidados = AgregarEConsolidarDados(
                    recordsList,
                    cabecalhoDimensaoReal,
                    cabecalhoMetricaReal,
                    ehDimensaoTemporal);

                resultadosFinais.Add(new ResultadoGrafico
                {
                    Titulo = analise.titulo_grafico,
                    TipoGrafico = analise.tipo_grafico,
                    Dados = dadosConsolidados
                });
            }
        }

        return resultadosFinais;
    }

    internal List<ItemGraficoDto> AgregarEConsolidarDados(
        List<dynamic> recordsList,
        string cabecalhoDimensaoReal,
        string cabecalhoMetricaReal,
        bool ehDimensaoTemporal)
    {
        var dadosAgrupados = recordsList
            .AsParallel()
            .GroupBy(rec => ((IDictionary<string, object>)rec)[cabecalhoDimensaoReal])
            .Select(g => new ItemGraficoDto(
                Categoria: g.Key ?? "Não Identificado",
                Valor: g.Sum(rec => _preparacaoService.ConverterParaDecimal(((IDictionary<string, object>)rec)[cabecalhoMetricaReal]))))
            .ToList();

        if (ehDimensaoTemporal)
        {
            return OrdenarEFormatarSerieTemporal(dadosAgrupados);
        }

        var ordenado = dadosAgrupados.OrderByDescending(x => x.Valor).ToList();
        return AplicarTopNComOutros(ordenado, LimiteTopCategorias);
    }

    private static List<ItemGraficoDto> OrdenarEFormatarSerieTemporal(List<ItemGraficoDto> itens)
    {
        var convertidos = itens
            .Select(item => new
            {
                Data = TentarConverterParaData(item.Categoria),
                item.Categoria,
                item.Valor
            })
            .ToList();

        var validos = convertidos.Where(x => x.Data.HasValue).ToList();
        var invalidos = convertidos
            .Where(x => !x.Data.HasValue)
            .OrderByDescending(x => x.Valor)
            .Select(x => new ItemGraficoDto(x.Categoria, x.Valor))
            .ToList();

        if (validos.Count == 0)
        {
            return invalidos;
        }

        var diasDistintos = validos.Select(x => x.Data!.Value.Date).Distinct().Count();
        List<ItemGraficoDto> serieOrdenada;

        if (diasDistintos > LimiteDiasAntesAgruparPorMes)
        {
            // Agrupa séries longas por Mês/Ano para preservar legibilidade visual
            serieOrdenada = validos
                .GroupBy(x => new DateTime(x.Data!.Value.Year, x.Data!.Value.Month, 1))
                .OrderBy(g => g.Key)
                .Select(g => new ItemGraficoDto(
                    Categoria: g.Key.ToString("MM/yyyy", CulturaPtBr),
                    Valor: g.Sum(x => x.Valor)))
                .ToList();
        }
        else
        {
            serieOrdenada = validos
                .GroupBy(x => x.Data!.Value.Date)
                .OrderBy(g => g.Key)
                .Select(g => new ItemGraficoDto(
                    Categoria: g.Key.ToString("dd/MM/yyyy", CulturaPtBr),
                    Valor: g.Sum(x => x.Valor)))
                .ToList();
        }

        serieOrdenada.AddRange(invalidos);
        return serieOrdenada;
    }

    private static List<ItemGraficoDto> AplicarTopNComOutros(List<ItemGraficoDto> itensOrdenadosDecrescente, int topN)
    {
        if (itensOrdenadosDecrescente.Count <= topN)
        {
            return itensOrdenadosDecrescente;
        }

        var principais = itensOrdenadosDecrescente.Take(topN).ToList();
        var somaRestante = itensOrdenadosDecrescente.Skip(topN).Sum(x => x.Valor);

        principais.Add(new ItemGraficoDto("Outros", somaRestante));
        return principais;
    }

    private async Task<List<AnaliseSugerida>?> ObterPlanoDeAnaliseAsync(
        string[] headers,
        List<PerfilColuna> perfilColunas,
        string contexto)
    {
        var apiKey = _configuration["Gemini:ApiKey"] ?? throw new InvalidOperationException("Chave da API do Gemini não configurada.");

        var googleAi = new GoogleAI(apiKey);
        var model = googleAi.GenerativeModel(ModeloGemini);

        var promptText = MontarPromptPlanoAnalise(perfilColunas, contexto);

        var response = await model.GenerateContent(promptText);
        var responseText = response?.Text?.Trim() ?? string.Empty;

        return ProcessarERefinarPlanoAnalise(responseText, headers, perfilColunas);
    }

    internal string MontarPromptPlanoAnalise(
        List<PerfilColuna> perfilColunas,
        string contexto)
    {
        var linhasMetadados = new StringBuilder();
        foreach (var perfil in perfilColunas)
        {
            var papelSemantico = perfil.TipoSemantico switch
            {
                TipoSemanticoColuna.NumericoMonetario => "Métrica Numérica (Moeda/Financeiro)",
                TipoSemanticoColuna.NumericoQuantidade => "Métrica Numérica (Quantidade/Contagem)",
                TipoSemanticoColuna.DataTemporal => "Dimensão Temporal (Data/Período)",
                TipoSemanticoColuna.TextoCategoria => $"Dimensão Categórica (Valores únicos na amostra: {perfil.CardinalidadeAmostra})",
                TipoSemanticoColuna.TextoIdentificador => "Identificador/Código/Chave [REGRA CRÍTICA: NUNCA USAR COMO MÉTRICA DE SOMA]",
                TipoSemanticoColuna.TextoLivre => "Texto Livre/Narrativo (Não recomendado para agrupamento)",
                _ => "Outro"
            };

            var exemplosFormatados = perfil.ExemplosAmostra != null && perfil.ExemplosAmostra.Count > 0
                ? string.Join(", ", perfil.ExemplosAmostra.Select(e => $"\"{e}\""))
                : "nenhum";

            linhasMetadados.AppendLine($"- Coluna [{perfil.Indice}]: \"{perfil.Nome}\" | Papel: {papelSemantico} | Exemplos: [{exemplosFormatados}]");
        }

        return $$"""
                 Você é um motor analítico e planejador de Business Intelligence (BI).
                 Sua missão é planejar análises de dados altamente relevantes cruzando dimensões e métricas compatíveis.

                 OBJETIVO DE NEGÓCIO DO USUÁRIO:
                 "{{contexto}}"

                 METADADOS E PERFIL SEMÂNTICO DAS COLUNAS DISPONÍVEIS:
                 {{linhasMetadados.ToString().TrimEnd()}}

                 DIRETRIZES ANALÍTICAS OBRIGATÓRIAS:
                 1. REGRA DE OURO (MÉTRICAS): Utilize EXCLUSIVAMENTE colunas de Métrica Numérica (Moeda ou Quantidade) como 'indice_metrica'. NUNCA utilize Identificador, Texto Livre, Texto Categórico ou Data.
                 2. COMPATIBILIDADE DE GRÁFICOS:
                    - 'linha': Use preferencialmente quando 'indice_dimensao' for uma coluna Temporal (Data/Período).
                    - 'pizza': Use apenas para colunas Categóricas com baixa cardinalidade (<= 7 categorias distintas).
                    - 'barras': Ideal para comparações entre categorias e métricas numéricas.
                 3. Sugira até 10 análises estratégicas que respondam diretamente ao objetivo do usuário.
                 4. Retorne EXCLUSIVAMENTE um array JSON válido contendo objetos no formato abaixo (sem texto conversacional antes ou depois):

                 [
                   {
                     "titulo_grafico": "Descrição clara e executiva do gráfico",
                     "tipo_grafico": "barras|linha|pizza",
                     "indice_dimensao": <numero_do_indice_da_dimensao>,
                     "indice_metrica": <numero_do_indice_da_metrica>
                   }
                 ]
                 """;
    }

    internal List<AnaliseSugerida>? ProcessarERefinarPlanoAnalise(
        string responseText,
        string[] headers,
        List<PerfilColuna> perfilColunas)
    {
        if (string.IsNullOrWhiteSpace(responseText)) return null;

        var matchJson = Regex.Match(responseText, @"\[\s*\{[\s\S]*\}\s*\]");
        if (!matchJson.Success)
        {
            return null;
        }

        var opcoesJson = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var sugestoesBrutas = JsonSerializer.Deserialize<List<AnaliseSugerida>>(matchJson.Value, opcoesJson);

        if (sugestoesBrutas == null || sugestoesBrutas.Count == 0)
        {
            return null;
        }

        var totalColunas = headers.Length;
        var colunasPorIndice = perfilColunas.ToDictionary(p => p.Indice);
        var sugestoesValidadas = new List<AnaliseSugerida>();

        foreach (var analise in sugestoesBrutas)
        {
            if (analise.indice_dimensao < 0 || analise.indice_dimensao >= totalColunas ||
                analise.indice_metrica < 0 || analise.indice_metrica >= totalColunas)
            {
                continue;
            }

            // Rejeita qualquer métrica que não seja estritamente numérica (Moeda ou Quantidade)
            if (colunasPorIndice.TryGetValue(analise.indice_metrica, out var perfilMetrica) &&
                perfilMetrica.TipoSemantico != TipoSemanticoColuna.NumericoMonetario &&
                perfilMetrica.TipoSemantico != TipoSemanticoColuna.NumericoQuantidade)
            {
                continue;
            }

            var tipoNormalizado = analise.tipo_grafico?.ToLowerInvariant().Trim();
            analise.tipo_grafico = tipoNormalizado is "barras" or "linha" or "pizza"
                ? tipoNormalizado
                : "barras";

            sugestoesValidadas.Add(analise);

            if (sugestoesValidadas.Count >= LimiteMaximoSugestoes)
            {
                break;
            }
        }

        return sugestoesValidadas.Count > 0 ? sugestoesValidadas : null;
    }

    private static DateTime? TentarConverterParaData(object? valorCategoria)
    {
        if (valorCategoria is DateTime dataNativa)
        {
            return dataNativa;
        }

        var texto = Convert.ToString(valorCategoria, CultureInfo.InvariantCulture)?.Trim();
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        if (DateTime.TryParseExact(
                texto,
                new[] { "dd/MM/yyyy", "dd/MM/yyyy HH:mm:ss", "yyyy-MM-dd", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM" },
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var dtExata))
        {
            return dtExata;
        }

        if (DateTime.TryParse(texto, CulturaPtBr, DateTimeStyles.None, out var dtPtBr))
        {
            return dtPtBr;
        }

        if (DateTime.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dtInvariant))
        {
            return dtInvariant;
        }

        return null;
    }
}
