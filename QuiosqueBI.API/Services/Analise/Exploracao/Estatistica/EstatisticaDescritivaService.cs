using System.Globalization;
using QuiosqueBI.API.Models;
using QuiosqueBI.API.Services.Analise.Preparacao;

namespace QuiosqueBI.API.Services.Analise.Exploracao.Estatistica;

/// <summary>
/// Motor estatístico determinístico executado localmente para cálculo de BoxPlot, Histograma e Pareto.
/// </summary>
public class EstatisticaDescritivaService : IEstatisticaDescritivaService
{
    private const int MinimoObservacoesPorGrupoBoxPlot = 5;
    private const int MinimoGruposBoxPlot = 2;
    private const int MaximoGruposBoxPlot = 12;

    private const int MinimoObservacoesHistograma = 10;
    private const int MinimoObservacoesFreedmanDiaconis = 15;
    private const int MinimoBinsHistograma = 5;
    private const int MaximoBinsHistograma = 25;

    private const int MinimoCategoriasPareto = 3;

    private static readonly CultureInfo CulturaPtBr = new("pt-BR");
    private readonly IPreparacaoService _preparacaoService;

    public EstatisticaDescritivaService(IPreparacaoService preparacaoService)
    {
        _preparacaoService = preparacaoService;
    }

    public ResultadoBoxPlotDto? CalcularBoxPlot(
        List<dynamic> registros,
        string cabecalhoDimensao,
        string cabecalhoMetrica)
    {
        if (registros == null || registros.Count == 0)
        {
            return null;
        }

        var gruposPorChave = new Dictionary<string, (string Rotulo, List<decimal> Valores)>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in registros)
        {
            if (item is not IDictionary<string, object> dict) continue;

            if (!dict.TryGetValue(cabecalhoDimensao, out var valorDimensao) || valorDimensao == null) continue;
            var categoria = valorDimensao.ToString()?.Trim();
            if (string.IsNullOrWhiteSpace(categoria) ||
                string.Equals(categoria, "Não Identificado", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!gruposPorChave.TryGetValue(categoria, out var grupo))
            {
                grupo = (categoria, new List<decimal>());
                gruposPorChave[categoria] = grupo;
            }

            if (dict.TryGetValue(cabecalhoMetrica, out var valorMetrica) &&
                _preparacaoService.TentarConverterParaDecimal(valorMetrica, out var numero))
            {
                grupo.Valores.Add(numero);
            }
        }

        if (gruposPorChave.Count < MinimoGruposBoxPlot || gruposPorChave.Count > MaximoGruposBoxPlot)
        {
            return null;
        }

        // Regra estrita: 100% dos grupos devem possuir pelo menos 5 observações válidas
        if (gruposPorChave.Values.Any(g => g.Valores.Count < MinimoObservacoesPorGrupoBoxPlot))
        {
            return null;
        }

        var itensBoxPlot = new List<ItemBoxPlotDto>(gruposPorChave.Count);
        int totalObservacoes = 0;
        int totalOutliersModerados = 0;
        int totalOutliersExtremos = 0;

        foreach (var (_, (rotulo, valores)) in gruposPorChave)
        {
            valores.Sort();

            int n = valores.Count;
            totalObservacoes += n;

            decimal q1 = CalcularQuantilTipo7(valores, 0.25m);
            decimal mediana = CalcularQuantilTipo7(valores, 0.50m);
            decimal q3 = CalcularQuantilTipo7(valores, 0.75m);
            decimal iqr = q3 - q1;

            decimal cercaInferiorInterna = q1 - 1.5m * iqr;
            decimal cercaSuperiorInterna = q3 + 1.5m * iqr;
            decimal cercaInferiorExterna = q1 - 3.0m * iqr;
            decimal cercaSuperiorExterna = q3 + 3.0m * iqr;

            decimal? bigodeInferior = null;
            decimal? bigodeSuperior = null;
            var outliersModerados = new List<decimal>();
            var outliersExtremos = new List<decimal>();

            foreach (var v in valores)
            {
                if (v < cercaInferiorExterna || v > cercaSuperiorExterna)
                {
                    outliersExtremos.Add(Math.Round(v, 4));
                }
                else if (v < cercaInferiorInterna || v > cercaSuperiorInterna)
                {
                    outliersModerados.Add(Math.Round(v, 4));
                }
                else
                {
                    if (!bigodeInferior.HasValue)
                    {
                        bigodeInferior = v;
                    }
                    bigodeSuperior = v;
                }
            }

            decimal media = valores.Average();
            decimal desvioPadrao = CalcularDesvioPadraoAmostral(valores, media);

            totalOutliersModerados += outliersModerados.Count;
            totalOutliersExtremos += outliersExtremos.Count;

            itensBoxPlot.Add(new ItemBoxPlotDto(
                Categoria: rotulo,
                N: n,
                BigodeInferior: Math.Round(bigodeInferior ?? q1, 4),
                Q1: Math.Round(q1, 4),
                Mediana: Math.Round(mediana, 4),
                Q3: Math.Round(q3, 4),
                BigodeSuperior: Math.Round(bigodeSuperior ?? q3, 4),
                Media: Math.Round(media, 4),
                DesvioPadrao: desvioPadrao,
                Iqr: Math.Round(iqr, 4),
                MinimoAbsoluto: Math.Round(valores[0], 4),
                MaximoAbsoluto: Math.Round(valores[n - 1], 4),
                OutliersModerados: outliersModerados,
                OutliersExtremos: outliersExtremos
            ));
        }

        var gruposOrdenados = itensBoxPlot
            .OrderByDescending(g => g.Mediana)
            .ThenByDescending(g => g.Media)
            .ThenBy(g => g.Categoria, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var metadados = new MetadadosBoxPlotDto(
            TotalObservacoes: totalObservacoes,
            TotalGrupos: gruposOrdenados.Count,
            TotalOutliersModerados: totalOutliersModerados,
            TotalOutliersExtremos: totalOutliersExtremos,
            MetodoQuantil: "Tipo 7",
            MetodoBigodes: "Adjacentes (1,5·IQR / 3,0·IQR)"
        );

        return new ResultadoBoxPlotDto(gruposOrdenados, metadados);
    }

    public ResultadoHistogramaDto? CalcularHistograma(
        List<dynamic> registros,
        string cabecalhoMetrica)
    {
        if (registros == null || registros.Count == 0)
        {
            return null;
        }

        var valores = new List<decimal>();
        foreach (var item in registros)
        {
            if (item is not IDictionary<string, object> dict) continue;

            if (dict.TryGetValue(cabecalhoMetrica, out var valorMetrica) &&
                _preparacaoService.TentarConverterParaDecimal(valorMetrica, out var numero))
            {
                valores.Add(numero);
            }
        }

        int n = valores.Count;
        if (n < MinimoObservacoesHistograma)
        {
            return null;
        }

        valores.Sort();
        decimal minimo = valores[0];
        decimal maximo = valores[n - 1];

        if (minimo >= maximo)
        {
            return null;
        }

        decimal q1 = CalcularQuantilTipo7(valores, 0.25m);
        decimal mediana = CalcularQuantilTipo7(valores, 0.50m);
        decimal q3 = CalcularQuantilTipo7(valores, 0.75m);
        decimal iqr = q3 - q1;
        decimal media = valores.Average();
        decimal desvioPadrao = CalcularDesvioPadraoAmostral(valores, media);

        int kBruto;
        string regraUtilizada;

        if (n < MinimoObservacoesFreedmanDiaconis || iqr <= 0m)
        {
            kBruto = (int)Math.Ceiling(1.0 + Math.Log2(n));
            regraUtilizada = "Sturges";
        }
        else
        {
            double larguraFd = 2.0 * (double)iqr / Math.Cbrt(n);
            if (larguraFd > 0.0 && !double.IsInfinity(larguraFd) && !double.IsNaN(larguraFd))
            {
                double estimativa = (double)(maximo - minimo) / larguraFd;
                kBruto = estimativa > MaximoBinsHistograma
                    ? MaximoBinsHistograma
                    : (int)Math.Ceiling(estimativa);
                regraUtilizada = "Freedman-Diaconis";
            }
            else
            {
                kBruto = (int)Math.Ceiling(1.0 + Math.Log2(n));
                regraUtilizada = "Sturges";
            }
        }

        int k = Math.Clamp(kBruto, MinimoBinsHistograma, MaximoBinsHistograma);
        decimal amplitude = maximo - minimo;
        decimal larguraBin = amplitude / k;

        var frequencias = new int[k];
        foreach (var v in valores)
        {
            int indiceBin = v == maximo
                ? k - 1
                : (int)Math.Floor((v - minimo) / larguraBin);
            indiceBin = Math.Clamp(indiceBin, 0, k - 1);
            frequencias[indiceBin]++;
        }

        var bins = new List<BinHistogramaDto>(k);
        for (int b = 0; b < k; b++)
        {
            decimal limInf = minimo + b * larguraBin;
            decimal limSup = b == k - 1 ? maximo : minimo + (b + 1) * larguraBin;

            decimal limInfArred = Math.Round(limInf, 4);
            decimal limSupArred = Math.Round(limSup, 4);
            decimal percentual = Math.Round(100m * frequencias[b] / n, 2);

            string rotulo = $"{FormatarNumeroRotulo(limInfArred, larguraBin)} – {FormatarNumeroRotulo(limSupArred, larguraBin)}";

            bins.Add(new BinHistogramaDto(
                LimiteInferior: limInfArred,
                LimiteSuperior: limSupArred,
                Rotulo: rotulo,
                Frequencia: frequencias[b],
                Percentual: percentual
            ));
        }

        var metadados = new MetadadosHistogramaDto(
            N: n,
            Media: Math.Round(media, 4),
            Mediana: Math.Round(mediana, 4),
            DesvioPadrao: desvioPadrao,
            Iqr: Math.Round(iqr, 4),
            Minimo: Math.Round(minimo, 4),
            Maximo: Math.Round(maximo, 4),
            QuantidadeBins: k,
            LarguraBin: Math.Round(larguraBin, 4),
            RegraUtilizada: regraUtilizada
        );

        return new ResultadoHistogramaDto(bins, metadados);
    }

    public ResultadoParetoDto? CalcularPareto(
        List<dynamic> registros,
        string cabecalhoDimensao,
        string cabecalhoMetrica)
    {
        if (registros == null || registros.Count == 0)
        {
            return null;
        }

        var totaisPorGrupo = new Dictionary<string, (string Rotulo, decimal Soma)>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in registros)
        {
            if (item is not IDictionary<string, object> dict) continue;

            if (!dict.TryGetValue(cabecalhoDimensao, out var valorDimensao) || valorDimensao == null) continue;
            var categoria = valorDimensao.ToString()?.Trim();
            if (string.IsNullOrWhiteSpace(categoria) ||
                string.Equals(categoria, "Não Identificado", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!dict.TryGetValue(cabecalhoMetrica, out var valorMetrica) ||
                !_preparacaoService.TentarConverterParaDecimal(valorMetrica, out var numero))
            {
                continue;
            }

            if (totaisPorGrupo.TryGetValue(categoria, out var existente))
            {
                totaisPorGrupo[categoria] = (existente.Rotulo, existente.Soma + numero);
            }
            else
            {
                totaisPorGrupo[categoria] = (categoria, numero);
            }
        }

        // Mantém estritamente valores positivos em ordem decrescente sem criar categoria "Outros"
        var ordenados = totaisPorGrupo.Values
            .Where(g => g.Soma > 0m)
            .OrderByDescending(g => g.Soma)
            .ThenBy(g => g.Rotulo, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (ordenados.Count < MinimoCategoriasPareto)
        {
            return null;
        }

        decimal totalGeral = ordenados.Sum(x => x.Soma);
        if (totalGeral <= 0m)
        {
            return null;
        }

        var itens = new List<ItemParetoDto>(ordenados.Count);
        decimal valorAcumulado = 0m;
        int quantidadeVitais = 0;
        decimal valorVitais = 0m;
        int indiceCorte80 = 0;

        for (int i = 0; i < ordenados.Count; i++)
        {
            var (rotulo, valor) = ordenados[i];
            decimal valorAcumuladoAnterior = valorAcumulado;
            valorAcumulado += valor;

            bool ehVital80 = valorAcumuladoAnterior < 0.8m * totalGeral;
            if (ehVital80)
            {
                quantidadeVitais++;
                valorVitais += valor;
                indiceCorte80 = i;
            }

            decimal pctIndividual = Math.Round((valor / totalGeral) * 100m, 2);
            decimal pctAcumulado = i == ordenados.Count - 1
                ? 100m
                : Math.Round((valorAcumulado / totalGeral) * 100m, 2);

            itens.Add(new ItemParetoDto(
                Categoria: rotulo,
                Valor: Math.Round(valor, 4),
                PercentualIndividual: pctIndividual,
                PercentualAcumulado: pctAcumulado,
                EhVital80: ehVital80
            ));
        }

        int quantidadeRestantes = ordenados.Count - quantidadeVitais;
        decimal valorRestantes = totalGeral - valorVitais;
        decimal pctCategoriasVitais = Math.Round((100m * quantidadeVitais) / ordenados.Count, 2);
        decimal pctValorVitais = Math.Round((100m * valorVitais) / totalGeral, 2);
        decimal pctValorRestantes = quantidadeRestantes == 0
            ? 0m
            : Math.Max(0m, Math.Round(100m - pctValorVitais, 2));

        var metadados = new MetadadosParetoDto(
            TotalGeral: Math.Round(totalGeral, 4),
            TotalCategorias: ordenados.Count,
            QuantidadeVitais80: quantidadeVitais,
            PercentualCategoriasVitais: pctCategoriasVitais,
            ValorVitais80: Math.Round(valorVitais, 4),
            PercentualValorVitais80: pctValorVitais,
            QuantidadeRestantes: quantidadeRestantes,
            ValorRestantes: Math.Round(valorRestantes, 4),
            PercentualValorRestantes: pctValorRestantes,
            IndiceCorte80: indiceCorte80
        );

        return new ResultadoParetoDto(itens, metadados);
    }

    public decimal CalcularQuantilTipo7(IReadOnlyList<decimal> valoresOrdenados, decimal probabilidade)
    {
        if (valoresOrdenados == null || valoresOrdenados.Count == 0)
        {
            throw new ArgumentException("A coleção de valores para cálculo de quantil não pode ser vazia.", nameof(valoresOrdenados));
        }

        if (probabilidade < 0m || probabilidade > 1m)
        {
            throw new ArgumentOutOfRangeException(nameof(probabilidade), "A probabilidade deve estar entre 0 e 1.");
        }

        int n = valoresOrdenados.Count;
        if (n == 1)
        {
            return valoresOrdenados[0];
        }

        decimal h = (n - 1) * probabilidade;
        int j = (int)Math.Floor(h);
        if (j >= n - 1)
        {
            return valoresOrdenados[n - 1];
        }

        decimal g = h - j;
        return valoresOrdenados[j] + g * (valoresOrdenados[j + 1] - valoresOrdenados[j]);
    }

    public decimal CalcularDesvioPadraoAmostral(IReadOnlyList<decimal> valores, decimal media)
    {
        if (valores == null || valores.Count <= 1)
        {
            return 0m;
        }

        double mediaDouble = (double)media;
        double somaQuadrados = 0.0;
        foreach (var v in valores)
        {
            double diff = (double)v - mediaDouble;
            somaQuadrados += diff * diff;
        }

        double variancia = somaQuadrados / (valores.Count - 1);
        double desvio = Math.Sqrt(Math.Max(0.0, variancia));

        if (double.IsNaN(desvio) || double.IsInfinity(desvio))
        {
            return 0m;
        }

        try
        {
            return Math.Round(Convert.ToDecimal(desvio), 4);
        }
        catch (OverflowException)
        {
            return 0m;
        }
    }

    private static string FormatarNumeroRotulo(decimal valor, decimal larguraBin)
    {
        int casas = larguraBin < 0.01m ? 4 : (larguraBin < 0.1m ? 3 : 2);
        string formato = casas switch
        {
            4 => "#,##0.####",
            3 => "#,##0.###",
            _ => "#,##0.##"
        };
        return Math.Round(valor, casas).ToString(formato, CulturaPtBr);
    }
}
