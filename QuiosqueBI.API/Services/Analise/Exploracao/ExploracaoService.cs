using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mscc.GenerativeAI;
using QuiosqueBI.API.Models;
using QuiosqueBI.API.Services.Analise.Exploracao.Estatistica;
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

    private static readonly HashSet<string> TiposBivariadosSuportados = new(StringComparer.OrdinalIgnoreCase)
    {
        "barras",
        "linha",
        "pizza",
        "pareto",
        "boxplot"
    };

    private readonly IConfiguration _configuration;
    private readonly IPreparacaoService _preparacaoService;
    private readonly IProfilingService _profilingService;
    private readonly IEstatisticaDescritivaService _estatisticaService;

    public ExploracaoService(
        IConfiguration configuration,
        IPreparacaoService preparacaoService,
        IProfilingService profilingService,
        IEstatisticaDescritivaService estatisticaService)
    {
        _configuration = configuration;
        _preparacaoService = preparacaoService;
        _profilingService = profilingService;
        _estatisticaService = estatisticaService;
    }

    public async Task<List<ResultadoGrafico>> GerarInsightsIniciaisAsync(DadosArquivo.RDadosArquivo dadosDoArquivo, string contexto)
    {
        var perfilColunas = _profilingService.AnalisarColunas(dadosDoArquivo);

        var planoDeAnalise = await ObterPlanoDeAnaliseAsync(dadosDoArquivo.Headers, perfilColunas, contexto);
        if (planoDeAnalise == null || planoDeAnalise.Count == 0)
        {
            return new List<ResultadoGrafico>();
        }

        return ExecutarPlanoAnalise(dadosDoArquivo, perfilColunas, planoDeAnalise);
    }

    internal List<ResultadoGrafico> ExecutarPlanoAnalise(
        DadosArquivo.RDadosArquivo dadosDoArquivo,
        List<PerfilColuna> perfilColunas,
        List<AnaliseSugerida> planoDeAnalise)
    {
        var resultadosFinais = new List<ResultadoGrafico>();
        var recordsList = dadosDoArquivo.Records.ToList();
        var perfisPorIndice = perfilColunas.ToDictionary(p => p.Indice);
        var combinacoesExecutadas = new HashSet<(string Tipo, int? Dimensao, int Metrica)>();
        var paresBarrasPlanejados = new HashSet<(int Dimensao, int Metrica)>(
            planoDeAnalise
                .Where(a => string.Equals(a.tipo_grafico?.Trim(), "barras", StringComparison.OrdinalIgnoreCase) && a.indice_dimensao.HasValue)
                .Select(a => (a.indice_dimensao!.Value, a.indice_metrica)));

        foreach (var analise in planoDeAnalise)
        {
            var cabecalhoMetricaReal = dadosDoArquivo.Headers[analise.indice_metrica];
            var tipo = analise.tipo_grafico?.ToLowerInvariant().Trim() ?? "barras";

            if (tipo == "histograma")
            {
                if (!combinacoesExecutadas.Add(("histograma", null, analise.indice_metrica)))
                {
                    continue;
                }

                var resultadoHistograma = _estatisticaService.CalcularHistograma(recordsList, cabecalhoMetricaReal);
                if (resultadoHistograma != null)
                {
                    resultadosFinais.Add(new ResultadoGrafico
                    {
                        Titulo = analise.titulo_grafico,
                        TipoGrafico = "histograma",
                        Dados = resultadoHistograma.Bins,
                        Metadados = resultadoHistograma.Metadados
                    });
                }
                continue;
            }

            if (!analise.indice_dimensao.HasValue)
            {
                continue;
            }

            int indiceDimensao = analise.indice_dimensao.Value;
            var cabecalhoDimensaoReal = dadosDoArquivo.Headers[indiceDimensao];

            var ehDimensaoTemporal =
                (perfisPorIndice.TryGetValue(indiceDimensao, out var perfilDimensao) &&
                 perfilDimensao.TipoSemantico == TipoSemanticoColuna.DataTemporal) ||
                cabecalhoDimensaoReal.ToLowerInvariant().Contains("data");

            var caiuEmFallbackBarras = false;

            if (tipo == "boxplot")
            {
                var resultadoBoxPlot = _estatisticaService.CalcularBoxPlot(
                    recordsList,
                    cabecalhoDimensaoReal,
                    cabecalhoMetricaReal);

                if (resultadoBoxPlot != null)
                {
                    if (combinacoesExecutadas.Add(("boxplot", indiceDimensao, analise.indice_metrica)))
                    {
                        resultadosFinais.Add(new ResultadoGrafico
                        {
                            Titulo = analise.titulo_grafico,
                            TipoGrafico = "boxplot",
                            Dados = resultadoBoxPlot.Grupos,
                            Metadados = resultadoBoxPlot.Metadados
                        });
                    }
                    continue;
                }

                // Fallback determinístico para barras caso algum grupo caia para N < 5 ou restem < 2 grupos
                tipo = "barras";
                caiuEmFallbackBarras = true;
            }
            else if (tipo == "pareto")
            {
                var resultadoPareto = _estatisticaService.CalcularPareto(
                    recordsList,
                    cabecalhoDimensaoReal,
                    cabecalhoMetricaReal);

                if (resultadoPareto != null)
                {
                    if (combinacoesExecutadas.Add(("pareto", indiceDimensao, analise.indice_metrica)))
                    {
                        resultadosFinais.Add(new ResultadoGrafico
                        {
                            Titulo = analise.titulo_grafico,
                            TipoGrafico = "pareto",
                            Dados = resultadoPareto.Itens,
                            Metadados = resultadoPareto.Metadados
                        });
                    }
                    continue;
                }

                // Fallback determinístico para barras caso não haja categorias positivas suficientes
                tipo = "barras";
                caiuEmFallbackBarras = true;
            }

            // Evita duplicar um gráfico de barras idêntico quando o fallback colide com um gráfico de barras já planejado
            if (caiuEmFallbackBarras && paresBarrasPlanejados.Contains((indiceDimensao, analise.indice_metrica)))
            {
                continue;
            }

            if (!combinacoesExecutadas.Add((tipo, indiceDimensao, analise.indice_metrica)))
            {
                continue;
            }

            var dadosConsolidados = AgregarEConsolidarDados(
                recordsList,
                cabecalhoDimensaoReal,
                cabecalhoMetricaReal,
                ehDimensaoTemporal);

            resultadosFinais.Add(new ResultadoGrafico
            {
                Titulo = analise.titulo_grafico,
                TipoGrafico = tipo,
                Dados = dadosConsolidados
            });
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

            var graficosElegiveis = ObterGraficosElegiveisEfetivos(perfil);
            var elegiveisFormatados = graficosElegiveis.Count > 0
                ? string.Join(", ", graficosElegiveis.Select(g => $"\"{g}\""))
                : "nenhum";

            linhasMetadados.AppendLine(
                $"- Coluna [{perfil.Indice}]: \"{perfil.Nome}\" | Papel: {papelSemantico} | Exemplos: [{exemplosFormatados}] | graficos_elegiveis: [{elegiveisFormatados}]");
        }

        return $$"""
                 Você é um motor analítico e planejador de Business Intelligence (BI).
                 Sua missão é planejar análises de dados altamente relevantes cruzando dimensões e métricas compatíveis.

                 OBJETIVO DE NEGÓCIO DO USUÁRIO:
                 "{{contexto}}"

                 METADADOS E PERFIL SEMÂNTICO DAS COLUNAS DISPONÍVEIS:
                 {{linhasMetadados.ToString().TrimEnd()}}

                 DIRETRIZES ANALÍTICAS OBRIGATÓRIAS:
                 1. REGRA DE OURO (MÉTRICAS E DIMENSÕES): Utilize EXCLUSIVAMENTE colunas de Métrica Numérica (Moeda ou Quantidade) como 'indice_metrica'. NUNCA utilize Identificador ou Texto Livre como 'indice_metrica' nem como 'indice_dimensao'.
                 2. COMPATIBILIDADE ESTRITA (graficos_elegiveis): Escolha 'tipo_grafico' EXCLUSIVAMENTE dentre os tipos listados em 'graficos_elegiveis' da coluna correspondente:
                    - 'linha': evolução temporal quando 'indice_dimensao' for Dimensão Temporal.
                    - 'pizza': composição proporcional em Dimensão Categórica com 2 a 7 categorias.
                    - 'barras': comparação direta entre categorias e métricas numéricas.
                    - 'pareto': concentração 80/20 e priorização em Dimensão Categórica elegível (3 a 30 categorias).
                    - 'boxplot': comparação de distribuição, mediana, quartis e outliers entre grupos em Dimensão Categórica elegível (todos os grupos com N >= 5).
                    - 'histograma': distribuição de frequência univariada de uma Métrica Numérica elegível; defina "indice_dimensao": null e informe apenas 'indice_metrica'.
                 3. Sugira até 10 análises estratégicas variadas (incluindo gráficos estatísticos elegíveis quando responderem ao objetivo do usuário), sem repetir combinações.
                 4. Retorne EXCLUSIVAMENTE um array JSON válido contendo objetos no formato abaixo (sem texto conversacional antes ou depois):

                 [
                   {
                     "titulo_grafico": "Descrição clara e executiva do gráfico",
                     "tipo_grafico": "barras|linha|pizza|pareto|boxplot",
                     "indice_dimensao": <numero_do_indice_da_dimensao>,
                     "indice_metrica": <numero_do_indice_da_metrica>
                   },
                   {
                     "titulo_grafico": "Distribuição de frequência da métrica",
                     "tipo_grafico": "histograma",
                     "indice_dimensao": null,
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
        List<AnaliseSugerida>? sugestoesBrutas;
        try
        {
            sugestoesBrutas = JsonSerializer.Deserialize<List<AnaliseSugerida>>(matchJson.Value, opcoesJson);
        }
        catch (JsonException)
        {
            return null;
        }

        if (sugestoesBrutas == null || sugestoesBrutas.Count == 0)
        {
            return null;
        }

        var totalColunas = headers.Length;
        var colunasPorIndice = perfilColunas.ToDictionary(p => p.Indice);
        var sugestoesValidadas = new List<AnaliseSugerida>();
        var combinacoesVistas = new HashSet<(string Tipo, int? Dimensao, int Metrica)>();

        foreach (var analise in sugestoesBrutas)
        {
            if (analise.indice_metrica < 0 || analise.indice_metrica >= totalColunas)
            {
                continue;
            }

            // Rejeita qualquer métrica que não seja estritamente numérica (Moeda ou Quantidade)
            if (!colunasPorIndice.TryGetValue(analise.indice_metrica, out var perfilMetrica) ||
                (perfilMetrica.TipoSemantico != TipoSemanticoColuna.NumericoMonetario &&
                 perfilMetrica.TipoSemantico != TipoSemanticoColuna.NumericoQuantidade))
            {
                continue;
            }

            var tipoNormalizado = analise.tipo_grafico?.ToLowerInvariant().Trim();

            if (tipoNormalizado == "histograma")
            {
                var elegiveisMetrica = ObterGraficosElegiveisEfetivos(perfilMetrica);
                if (!elegiveisMetrica.Contains("histograma", StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                analise.tipo_grafico = "histograma";
                analise.indice_dimensao = null;
            }
            else
            {
                if (!analise.indice_dimensao.HasValue ||
                    analise.indice_dimensao.Value < 0 ||
                    analise.indice_dimensao.Value >= totalColunas ||
                    analise.indice_dimensao.Value == analise.indice_metrica)
                {
                    continue;
                }

                if (!colunasPorIndice.TryGetValue(analise.indice_dimensao.Value, out var perfilDimensao))
                {
                    continue;
                }

                // Rejeita Identificador e Texto Livre como dimensão de agrupamento
                if (perfilDimensao.TipoSemantico == TipoSemanticoColuna.TextoIdentificador ||
                    perfilDimensao.TipoSemantico == TipoSemanticoColuna.TextoLivre)
                {
                    continue;
                }

                var elegiveisDimensao = ObterGraficosElegiveisEfetivos(perfilDimensao);
                if (elegiveisDimensao.Count == 0)
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(tipoNormalizado) &&
                    TiposBivariadosSuportados.Contains(tipoNormalizado) &&
                    elegiveisDimensao.Contains(tipoNormalizado, StringComparer.OrdinalIgnoreCase))
                {
                    analise.tipo_grafico = tipoNormalizado;
                }
                else if (elegiveisDimensao.Contains("barras", StringComparer.OrdinalIgnoreCase))
                {
                    analise.tipo_grafico = "barras";
                }
                else
                {
                    continue;
                }
            }

            var chave = (analise.tipo_grafico!, analise.indice_dimensao, analise.indice_metrica);
            if (!combinacoesVistas.Add(chave))
            {
                continue;
            }

            sugestoesValidadas.Add(analise);

            if (sugestoesValidadas.Count >= LimiteMaximoSugestoes)
            {
                break;
            }
        }

        return sugestoesValidadas.Count > 0 ? sugestoesValidadas : null;
    }

    private static List<string> ObterGraficosElegiveisEfetivos(PerfilColuna perfil)
    {
        if (perfil.GraficosElegiveis != null)
        {
            return perfil.GraficosElegiveis;
        }

        int card = perfil.CardinalidadePopulacao > 0 ? perfil.CardinalidadePopulacao : perfil.CardinalidadeAmostra;

        return perfil.TipoSemantico switch
        {
            TipoSemanticoColuna.TextoIdentificador => new List<string>(),
            TipoSemanticoColuna.TextoLivre => new List<string>(),
            TipoSemanticoColuna.DataTemporal => card > 0
                ? new List<string> { "linha", "barras" }
                : new List<string>(),
            TipoSemanticoColuna.TextoCategoria => MontarElegiveisCategoricosFallback(card),
            TipoSemanticoColuna.NumericoMonetario or TipoSemanticoColuna.NumericoQuantidade => card >= 2
                ? new List<string> { "histograma" }
                : new List<string>(),
            _ => new List<string>()
        };
    }

    private static List<string> MontarElegiveisCategoricosFallback(int cardinalidade)
    {
        var lista = new List<string>();
        if (cardinalidade >= 1) lista.Add("barras");
        if (cardinalidade >= 2 && cardinalidade <= 7) lista.Add("pizza");
        if (cardinalidade >= 3 && cardinalidade <= 30) lista.Add("pareto");
        return lista;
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
