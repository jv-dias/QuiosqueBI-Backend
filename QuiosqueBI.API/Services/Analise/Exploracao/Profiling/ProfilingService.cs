using System.Globalization;
using System.Text.RegularExpressions;
using QuiosqueBI.API.Models;
using QuiosqueBI.API.Services.Analise.Preparacao;

namespace QuiosqueBI.API.Services.Analise.Exploracao.Profiling;

/// <summary>
/// Serviço responsável por inspecionar colunas tabulares, inferir tipos semânticos,
/// estimar cardinalidade e anonimizar dados sensíveis.
/// </summary>
public class ProfilingService : IProfilingService
{
    private readonly IPreparacaoService _preparacaoService;

    public ProfilingService(IPreparacaoService preparacaoService)
    {
        _preparacaoService = preparacaoService;
    }

    public List<PerfilColuna> AnalisarColunas(DadosArquivo.RDadosArquivo dados)
    {
        if (dados == null || dados.Headers == null || dados.Headers.Length == 0)
        {
            return new List<PerfilColuna>();
        }

        var headers = dados.Headers;
        var recordsList = dados.Records?.Cast<IDictionary<string, object>>().ToList() ?? new List<IDictionary<string, object>>();
        int totalLinhas = recordsList.Count;

        if (totalLinhas == 0)
        {
            return headers.Select((h, i) => new PerfilColuna(
                Indice: i,
                Nome: h,
                TipoSemantico: TipoSemanticoColuna.TextoCategoria,
                CardinalidadeAmostra: 0,
                TaxaUnicidade: 0.0,
                ExemplosAmostra: new List<string>(),
                EhMetricaSugerida: false,
                EhDimensaoSugerida: true,
                CardinalidadePopulacao: 0,
                GraficosElegiveis: new List<string>()
            )).ToList();
        }

        var amostra = ExtrairAmostraEstatistica(recordsList, totalLinhas);
        var perfis = new List<PerfilColuna>();

        for (int i = 0; i < headers.Length; i++)
        {
            var nomeColuna = headers[i];
            var valoresAmostra = amostra
                .Select(r => r.ContainsKey(nomeColuna) ? r[nomeColuna]?.ToString()?.Trim() : null)
                .Where(v => !string.IsNullOrWhiteSpace(v) && !string.Equals(v, "Não Identificado", StringComparison.OrdinalIgnoreCase))
                .Select(v => v!)
                .ToList();

            var valoresDistintos = new HashSet<string>(valoresAmostra, StringComparer.OrdinalIgnoreCase);
            int cardinalidade = valoresDistintos.Count;
            double taxaUnicidade = valoresAmostra.Count > 0 ? (double)cardinalidade / valoresAmostra.Count : 0.0;

            var tipoSemantico = InferirTipoSemantico(nomeColuna, valoresAmostra, taxaUnicidade, cardinalidade);
            var exemplos = ObterExemplosAnonimizados(nomeColuna, tipoSemantico, valoresDistintos);

            var (cardinalidadePopulacao, graficosElegiveis) = CalcularElegibilidadePopulacional(
                recordsList,
                nomeColuna,
                tipoSemantico);

            bool ehMetrica = tipoSemantico == TipoSemanticoColuna.NumericoMonetario || tipoSemantico == TipoSemanticoColuna.NumericoQuantidade;
            bool ehDimensao = tipoSemantico == TipoSemanticoColuna.TextoCategoria || tipoSemantico == TipoSemanticoColuna.DataTemporal;

            perfis.Add(new PerfilColuna(
                Indice: i,
                Nome: nomeColuna,
                TipoSemantico: tipoSemantico,
                CardinalidadeAmostra: cardinalidade,
                TaxaUnicidade: Math.Round(taxaUnicidade, 4),
                ExemplosAmostra: exemplos,
                EhMetricaSugerida: ehMetrica,
                EhDimensaoSugerida: ehDimensao,
                CardinalidadePopulacao: cardinalidadePopulacao,
                GraficosElegiveis: graficosElegiveis
            ));
        }

        return perfis;
    }

    private (int CardinalidadePopulacao, List<string> GraficosElegiveis) CalcularElegibilidadePopulacional(
        List<IDictionary<string, object>> recordsList,
        string nomeColuna,
        TipoSemanticoColuna tipoSemantico)
    {
        switch (tipoSemantico)
        {
            case TipoSemanticoColuna.TextoIdentificador:
            case TipoSemanticoColuna.TextoLivre:
            {
                var distintos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var registro in recordsList)
                {
                    if (registro.TryGetValue(nomeColuna, out var valor) && valor != null)
                    {
                        var texto = valor.ToString()?.Trim();
                        if (!string.IsNullOrWhiteSpace(texto) &&
                            !string.Equals(texto, "Não Identificado", StringComparison.OrdinalIgnoreCase))
                        {
                            distintos.Add(texto);
                        }
                    }
                }
                return (distintos.Count, new List<string>());
            }

            case TipoSemanticoColuna.DataTemporal:
            {
                var distintos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var registro in recordsList)
                {
                    if (registro.TryGetValue(nomeColuna, out var valor) && valor != null)
                    {
                        var texto = valor.ToString()?.Trim();
                        if (!string.IsNullOrWhiteSpace(texto) &&
                            !string.Equals(texto, "Não Identificado", StringComparison.OrdinalIgnoreCase))
                        {
                            distintos.Add(texto);
                        }
                    }
                }

                var elegiveis = distintos.Count > 0
                    ? new List<string> { "linha", "barras" }
                    : new List<string>();
                return (distintos.Count, elegiveis);
            }

            case TipoSemanticoColuna.TextoCategoria:
            {
                var contagemGrupos = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (var registro in recordsList)
                {
                    if (registro.TryGetValue(nomeColuna, out var valor) && valor != null)
                    {
                        var texto = valor.ToString()?.Trim();
                        if (!string.IsNullOrWhiteSpace(texto) &&
                            !string.Equals(texto, "Não Identificado", StringComparison.OrdinalIgnoreCase))
                        {
                            contagemGrupos[texto] = contagemGrupos.TryGetValue(texto, out var atual) ? atual + 1 : 1;
                        }
                    }
                }

                int card = contagemGrupos.Count;
                var elegiveis = new List<string>();
                if (card >= 1)
                {
                    elegiveis.Add("barras");
                }
                if (card >= 2 && card <= 7)
                {
                    elegiveis.Add("pizza");
                }
                if (card >= 3 && card <= 30)
                {
                    elegiveis.Add("pareto");
                }
                if (card >= 2 && card <= 12 && contagemGrupos.Values.All(n => n >= 5))
                {
                    elegiveis.Add("boxplot");
                }

                return (card, elegiveis);
            }

            case TipoSemanticoColuna.NumericoMonetario:
            case TipoSemanticoColuna.NumericoQuantidade:
            {
                int nValidos = 0;
                decimal minimo = decimal.MaxValue;
                decimal maximo = decimal.MinValue;
                var distintos = new HashSet<decimal>();

                foreach (var registro in recordsList)
                {
                    if (registro.TryGetValue(nomeColuna, out var valor) &&
                        _preparacaoService.TentarConverterParaDecimal(valor, out var numero))
                    {
                        nValidos++;
                        distintos.Add(numero);
                        if (numero < minimo) minimo = numero;
                        if (numero > maximo) maximo = numero;
                    }
                }

                var elegiveis = (nValidos >= 10 && minimo < maximo)
                    ? new List<string> { "histograma" }
                    : new List<string>();

                return (distintos.Count, elegiveis);
            }

            default:
                return (0, new List<string>());
        }
    }

    /// <summary>
    /// Extrai amostra representativa usando passo sistemático nas três faixas de tamanho (pequena, média e grande).
    /// </summary>
    internal List<IDictionary<string, object>> ExtrairAmostraEstatistica(List<IDictionary<string, object>> records, int totalLinhas)
    {
        // Planilhas pequenas (N <= 400): analisa 100% dos registros
        if (totalLinhas <= 400)
        {
            return records;
        }

        // Planilhas médias (400 < N <= 10.000): correção para população finita com n0 = 384,16
        int nAlvo;
        if (totalLinhas <= 10000)
        {
            const double n0 = 384.16;
            nAlvo = (int)Math.Ceiling(n0 / (1.0 + (n0 - 1.0) / totalLinhas));
        }
        else
        {
            // Planilhas grandes (N > 10.000): teto amostral de 1.000 linhas
            nAlvo = 1000;
        }

        int passo = Math.Max(1, totalLinhas / nAlvo);
        var amostra = new List<IDictionary<string, object>>(nAlvo);

        for (int i = 0; i < totalLinhas && amostra.Count < nAlvo; i += passo)
        {
            amostra.Add(records[i]);
        }

        return amostra;
    }

    private TipoSemanticoColuna InferirTipoSemantico(
        string nomeColuna,
        List<string> valores,
        double taxaUnicidade,
        int cardinalidade)
    {
        var nomeNormalizado = nomeColuna.ToLowerInvariant();

        if (EhColunaTemporal(nomeNormalizado, valores))
        {
            return TipoSemanticoColuna.DataTemporal;
        }

        bool temCasasDecimais = false;
        bool temSimboloMoeda = false;
        bool ehNumerico = valores.Count > 0 && EhPredominantementeNumerico(valores, out temCasasDecimais, out temSimboloMoeda);

        if (EhColunaIdentificador(nomeColuna, nomeNormalizado, taxaUnicidade, cardinalidade, valores.Count, ehNumerico))
        {
            return TipoSemanticoColuna.TextoIdentificador;
        }

        if (ehNumerico)
        {
            if (temSimboloMoeda || temCasasDecimais || ContemTermoFinanceiro(nomeNormalizado))
            {
                return TipoSemanticoColuna.NumericoMonetario;
            }

            return TipoSemanticoColuna.NumericoQuantidade;
        }

        if (valores.Count > 0 && valores.Average(v => v.Length) > 60)
        {
            return TipoSemanticoColuna.TextoLivre;
        }

        return TipoSemanticoColuna.TextoCategoria;
    }

    private static bool EhColunaTemporal(string nomeNormalizado, List<string> valores)
    {
        string[] pistasDeData = { "data", "date", "dia", "mes", "mês", "ano", "hora", "periodo", "período", "vencimento", "nascimento", "criado", "fechamento" };
        bool pistaNoNome = pistasDeData.Any(p => nomeNormalizado.Contains(p));

        if (valores.Count == 0) return pistaNoNome;

        var culturaPtBr = new CultureInfo("pt-BR");
        int conversoesValidas = 0;
        foreach (var v in valores)
        {
            if (DateTime.TryParse(v, culturaPtBr, DateTimeStyles.None, out _) ||
                DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            {
                conversoesValidas++;
            }
        }

        double taxaConversao = (double)conversoesValidas / valores.Count;
        return (pistaNoNome && taxaConversao > 0.4) || taxaConversao > 0.75;
    }

    private static bool EhColunaIdentificador(
        string nomeOriginal,
        string nomeNormalizado,
        double taxaUnicidade,
        int cardinalidade,
        int totalValores,
        bool ehNumerico)
    {
        string[] termosIdentificadores = { "id", "cod", "código", "codigo", "cpf", "cnpj", "rg", "matricula", "matrícula", "sku", "uuid", "guid", "chave", "telefone", "celular", "email", "e-mail" };
        bool temPistaIdentificador = termosIdentificadores.Any(t =>
            nomeNormalizado.Equals(t, StringComparison.OrdinalIgnoreCase) ||
            nomeNormalizado.StartsWith($"{t}_", StringComparison.OrdinalIgnoreCase) ||
            nomeNormalizado.EndsWith($"_{t}", StringComparison.OrdinalIgnoreCase) ||
            nomeNormalizado.StartsWith($"{t}-", StringComparison.OrdinalIgnoreCase) ||
            nomeNormalizado.EndsWith($"-{t}", StringComparison.OrdinalIgnoreCase) ||
            nomeNormalizado.Contains("cod") ||
            nomeNormalizado.Contains("cpf") ||
            nomeNormalizado.Contains("cnpj"));

        if (!temPistaIdentificador)
        {
            // Detecta padrões camelCase/PascalCase como idProduto, codCliente ou produtoId
            temPistaIdentificador = Regex.IsMatch(nomeOriginal, @"^(id|cod|codigo|código)[A-Z]") ||
                                    Regex.IsMatch(nomeOriginal, @"(?<=[a-z])(Id|Cod|Codigo|Código)$");
        }

        if (temPistaIdentificador)
        {
            return true;
        }

        if (ehNumerico)
        {
            return false;
        }

        return totalValores >= 15 && taxaUnicidade >= 0.85;
    }

    private bool EhPredominantementeNumerico(List<string> valores, out bool temCasasDecimais, out bool temSimboloMoeda)
    {
        temCasasDecimais = false;
        temSimboloMoeda = false;

        if (valores.Count == 0) return false;

        int validos = 0;

        foreach (var v in valores)
        {
            if (!_preparacaoService.TentarConverterParaDecimal(v, out _))
            {
                continue;
            }

            validos++;

            if (v.Contains("R$", StringComparison.OrdinalIgnoreCase) || v.Contains('$') || v.Contains('€') || v.Contains('£'))
            {
                temSimboloMoeda = true;
            }

            var limpo = v.Replace("R$", "", StringComparison.OrdinalIgnoreCase)
                         .Replace("BRL", "", StringComparison.OrdinalIgnoreCase)
                         .Replace("USD", "", StringComparison.OrdinalIgnoreCase)
                         .Replace("$", "")
                         .Replace("€", "")
                         .Replace("£", "")
                         .Replace("%", "")
                         .Replace("(", "")
                         .Replace(")", "")
                         .Replace("+", "")
                         .Replace("-", "")
                         .Trim();

            var ehMilharPtBr = Regex.IsMatch(limpo, @"^[1-9]\d{0,2}(\.\d{3})+$");
            var ehMilharEnUs = Regex.IsMatch(limpo, @"^[1-9]\d{0,2}(,\d{3}){2,}$");

            if (!ehMilharPtBr && !ehMilharEnUs && (limpo.Contains(',') || limpo.Contains('.')))
            {
                temCasasDecimais = true;
            }
        }

        return (double)validos / valores.Count >= 0.75;
    }

    private static bool ContemTermoFinanceiro(string nomeNormalizado)
    {
        string[] termos = { "preco", "preço", "valor", "total", "custo", "receita", "faturamento", "subtotal", "lucro", "salario", "salário", "price", "revenue", "cost", "comissao", "comissão", "taxa", "desconto", "tarifa" };
        return termos.Any(t => nomeNormalizado.Contains(t));
    }

    private static List<string> ObterExemplosAnonimizados(
        string nomeColuna,
        TipoSemanticoColuna tipoSemantico,
        HashSet<string> valoresDistintos)
    {
        var nomeNormalizado = nomeColuna.ToLowerInvariant();
        string[] pistasPiiDiretas = { "cpf", "cnpj", "rg", "email", "e-mail", "telefone", "celular", "senha", "password", "paciente" };
        string[] contextosNaoPessoais = { "produto", "categoria", "tipo", "segmento", "perfil", "classe", "grupo", "plano", "canal", "loja", "marca", "empresa", "cidade", "estado", "regiao", "região" };

        bool contemPii = pistasPiiDiretas.Any(p => nomeNormalizado.Contains(p));

        if (!contemPii)
        {
            var ehNomeOuCliente = nomeNormalizado.Contains("nome") || nomeNormalizado.Contains("cliente");
            var ehQualificadorNaoPessoal = contextosNaoPessoais.Any(c => nomeNormalizado.Contains(c));
            contemPii = ehNomeOuCliente && !ehQualificadorNaoPessoal;
        }

        if (tipoSemantico == TipoSemanticoColuna.TextoIdentificador || contemPii)
        {
            return new List<string> { "[Anonimizado LGPD]" };
        }

        return valoresDistintos.Take(3).ToList();
    }
}
