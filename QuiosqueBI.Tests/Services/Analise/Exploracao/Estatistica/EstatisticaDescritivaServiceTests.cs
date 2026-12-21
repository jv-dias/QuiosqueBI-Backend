using AwesomeAssertions;
using QuiosqueBI.API.Services.Analise.Exploracao.Estatistica;
using QuiosqueBI.API.Services.Analise.Preparacao;
using Xunit;

namespace QuiosqueBI.Tests.Services.Analise.Exploracao.Estatistica;

public class EstatisticaDescritivaServiceTests
{
    private readonly EstatisticaDescritivaService _sut;

    public EstatisticaDescritivaServiceTests()
    {
        _sut = new EstatisticaDescritivaService(new PreparacaoService());
    }

    [Fact]
    public void CalcularQuantilTipo7_ComConjuntosConhecidos_DeveRetornarValoresExatos()
    {
        var impares = new decimal[] { 10m, 20m, 30m, 40m, 50m };
        _sut.CalcularQuantilTipo7(impares, 0.25m).Should().Be(20m);
        _sut.CalcularQuantilTipo7(impares, 0.50m).Should().Be(30m);
        _sut.CalcularQuantilTipo7(impares, 0.75m).Should().Be(40m);

        var pares = new decimal[] { 1m, 2m, 3m, 4m };
        _sut.CalcularQuantilTipo7(pares, 0.25m).Should().Be(1.75m);
        _sut.CalcularQuantilTipo7(pares, 0.50m).Should().Be(2.50m);
        _sut.CalcularQuantilTipo7(pares, 0.75m).Should().Be(3.25m);

        _sut.CalcularQuantilTipo7(new[] { 42m }, 0.50m).Should().Be(42m);
        _sut.CalcularQuantilTipo7(pares, 0m).Should().Be(1m);
        _sut.CalcularQuantilTipo7(pares, 1m).Should().Be(4m);
    }

    [Fact]
    public void CalcularQuantilTipo7_ComParametrosInvalidos_DeveLancarExcecao()
    {
        var actVazio = () => _sut.CalcularQuantilTipo7(Array.Empty<decimal>(), 0.5m);
        var actProbInvalida = () => _sut.CalcularQuantilTipo7(new[] { 1m, 2m }, 1.5m);

        actVazio.Should().Throw<ArgumentException>();
        actProbInvalida.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void CalcularDesvioPadraoAmostral_ComConjuntoConhecido_DeveUsarDenominadorNMenosUm()
    {
        // Média = 5; soma dos quadrados = 32; variância amostral = 32/7 = 4.571428...; sqrt = 2.1381
        var valores = new decimal[] { 2m, 4m, 4m, 4m, 5m, 5m, 7m, 9m };

        var dp = _sut.CalcularDesvioPadraoAmostral(valores, 5m);

        dp.Should().Be(2.1381m);
        _sut.CalcularDesvioPadraoAmostral(new[] { 10m }, 10m).Should().Be(0m);
        _sut.CalcularDesvioPadraoAmostral(new[] { 10m, 10m, 10m }, 10m).Should().Be(0m);
    }

    [Fact]
    public void CalcularBoxPlot_ComOutliersModeradosEExtremos_DeveCalcularBigodesAdjacentesESepararOutliers()
    {
        // Grupo A: [10, 12, 13, 14, 15, 16, 17, 18, 28, 45] (n = 10)
        // Q1 (h=2.25) = 13 + 0.25*(14-13) = 13.25
        // Mediana (h=4.5) = 15.5
        // Q3 (h=6.75) = 17 + 0.75*(18-17) = 17.75
        // IQR = 4.5; cerca sup interna = 17.75 + 6.75 = 24.5; cerca sup externa = 17.75 + 13.5 = 31.25
        // Bigode superior = 18 (valor adjacente real <= 24.5); 28 = moderado; 45 = extremo
        var registros = new List<dynamic>();
        foreach (var v in new[] { 10m, 12m, 13m, 14m, 15m, 16m, 17m, 18m, 28m, 45m })
        {
            registros.Add(new Dictionary<string, object> { ["Regiao"] = "Sul", ["Valor"] = v });
        }
        // Também inclui células inválidas em Sul que devem ser descartadas sem imputar zero
        registros.Add(new Dictionary<string, object> { ["Regiao"] = "Sul", ["Valor"] = "Não Identificado" });
        registros.Add(new Dictionary<string, object> { ["Regiao"] = "Sul", ["Valor"] = "" });

        foreach (var v in new[] { 100m, 110m, 120m, 130m, 140m })
        {
            registros.Add(new Dictionary<string, object> { ["Regiao"] = "Norte", ["Valor"] = v });
        }

        var resultado = _sut.CalcularBoxPlot(registros, "Regiao", "Valor");

        resultado.Should().NotBeNull();
        resultado!.Grupos.Should().HaveCount(2);

        // Ordenado por mediana decrescente: Norte (120) antes de Sul (15.5)
        resultado.Grupos[0].Categoria.Should().Be("Norte");
        resultado.Grupos[0].N.Should().Be(5);
        resultado.Grupos[0].Mediana.Should().Be(120m);
        resultado.Grupos[0].OutliersModerados.Should().BeEmpty();
        resultado.Grupos[0].OutliersExtremos.Should().BeEmpty();

        var sul = resultado.Grupos[1];
        sul.Categoria.Should().Be("Sul");
        sul.N.Should().Be(10); // Não imputou zero para as 2 células inválidas
        sul.Q1.Should().Be(13.25m);
        sul.Mediana.Should().Be(15.5m);
        sul.Q3.Should().Be(17.75m);
        sul.Iqr.Should().Be(4.5m);
        sul.BigodeInferior.Should().Be(10m);
        sul.BigodeSuperior.Should().Be(18m); // Valor adjacente real (não 24.5)
        sul.OutliersModerados.Should().Equal(28m);
        sul.OutliersExtremos.Should().Equal(45m);
        sul.Media.Should().Be(18.8m);

        resultado.Metadados.TotalObservacoes.Should().Be(15);
        resultado.Metadados.TotalGrupos.Should().Be(2);
        resultado.Metadados.TotalOutliersModerados.Should().Be(1);
        resultado.Metadados.TotalOutliersExtremos.Should().Be(1);
        resultado.Metadados.MetodoQuantil.Should().Be("Tipo 7");
    }

    [Fact]
    public void CalcularBoxPlot_QuandoUmGrupoCaiAbaixoDeCincoAposDescartarInvalidos_DeveRetornarNull()
    {
        var registros = new List<dynamic>();
        for (int i = 0; i < 6; i++)
        {
            registros.Add(new Dictionary<string, object> { ["Cat"] = "A", ["Valor"] = (i + 1) * 10m });
        }

        // Grupo B tem 6 linhas, mas 2 são inválidas -> restam apenas 4 válidas (< 5)
        for (int i = 0; i < 4; i++)
        {
            registros.Add(new Dictionary<string, object> { ["Cat"] = "B", ["Valor"] = (i + 1) * 15m });
        }
        registros.Add(new Dictionary<string, object> { ["Cat"] = "B", ["Valor"] = "Não Identificado" });
        registros.Add(new Dictionary<string, object> { ["Cat"] = "B", ["Valor"] = "invalido" });

        var resultado = _sut.CalcularBoxPlot(registros, "Cat", "Valor");

        resultado.Should().BeNull();
    }

    [Fact]
    public void CalcularBoxPlot_ComMenosDeDoisOuMaisDeDozeGrupos_DeveRetornarNull()
    {
        var umGrupo = Enumerable.Range(1, 10)
            .Select(i => (dynamic)new Dictionary<string, object> { ["Cat"] = "Unico", ["Valor"] = i * 10m })
            .ToList();

        _sut.CalcularBoxPlot(umGrupo, "Cat", "Valor").Should().BeNull();

        var trezeGrupos = new List<dynamic>();
        for (int g = 1; g <= 13; g++)
        {
            for (int i = 1; i <= 5; i++)
            {
                trezeGrupos.Add(new Dictionary<string, object> { ["Cat"] = $"G{g}", ["Valor"] = i * 10m });
            }
        }

        _sut.CalcularBoxPlot(trezeGrupos, "Cat", "Valor").Should().BeNull();
    }

    [Fact]
    public void CalcularHistograma_ComNAcimaDeQuinzeEIqrPositivo_DeveUsarFreedmanDiaconisESomarN()
    {
        var registros = Enumerable.Range(1, 60)
            .Select(i => (dynamic)new Dictionary<string, object> { ["Valor"] = i * 2.5m })
            .ToList();
        // Adiciona células inválidas que não devem entrar na contagem
        registros.Add(new Dictionary<string, object> { ["Valor"] = "Não Identificado" });

        var resultado = _sut.CalcularHistograma(registros, "Valor");

        resultado.Should().NotBeNull();
        resultado!.Metadados.N.Should().Be(60);
        resultado.Metadados.RegraUtilizada.Should().Be("Freedman-Diaconis");
        resultado.Metadados.QuantidadeBins.Should().BeInRange(5, 25);
        resultado.Bins.Should().HaveCount(resultado.Metadados.QuantidadeBins);
        resultado.Bins.Sum(b => b.Frequencia).Should().Be(60);
        resultado.Metadados.Minimo.Should().Be(2.5m);
        resultado.Metadados.Maximo.Should().Be(150m);
    }

    [Fact]
    public void CalcularHistograma_ComNEntreDezEQuatorze_DeveAplicarFallbackSturges()
    {
        var registros = Enumerable.Range(1, 12)
            .Select(i => (dynamic)new Dictionary<string, object> { ["Valor"] = i * 10m })
            .ToList();

        var resultado = _sut.CalcularHistograma(registros, "Valor");

        resultado.Should().NotBeNull();
        resultado!.Metadados.N.Should().Be(12);
        resultado.Metadados.RegraUtilizada.Should().Be("Sturges");
        // Sturges para n=12: ceil(1 + log2(12)) = ceil(4.58) = 5
        resultado.Metadados.QuantidadeBins.Should().Be(5);
        resultado.Bins.Sum(b => b.Frequencia).Should().Be(12);
    }

    [Fact]
    public void CalcularHistograma_ComIqrZeroEMinMenorQueMax_DeveAplicarFallbackSturges()
    {
        var registros = new List<dynamic>();
        for (int i = 0; i < 18; i++)
        {
            registros.Add(new Dictionary<string, object> { ["Valor"] = 50m });
        }
        registros.Add(new Dictionary<string, object> { ["Valor"] = 10m });
        registros.Add(new Dictionary<string, object> { ["Valor"] = 200m });

        var resultado = _sut.CalcularHistograma(registros, "Valor");

        resultado.Should().NotBeNull();
        resultado!.Metadados.Iqr.Should().Be(0m);
        resultado.Metadados.RegraUtilizada.Should().Be("Sturges");
        resultado.Metadados.QuantidadeBins.Should().BeInRange(5, 25);
        resultado.Bins.Sum(b => b.Frequencia).Should().Be(20);
    }

    [Fact]
    public void CalcularHistograma_ComOutlierExtremo_DeveRespeitarTetoPraticoDeVinteECincoBins()
    {
        var registros = new List<dynamic>();
        for (int i = 1; i <= 50; i++)
        {
            registros.Add(new Dictionary<string, object> { ["Valor"] = 100m + (i % 5) });
        }
        registros.Add(new Dictionary<string, object> { ["Valor"] = 100000m });

        var resultado = _sut.CalcularHistograma(registros, "Valor");

        resultado.Should().NotBeNull();
        resultado!.Metadados.QuantidadeBins.Should().Be(25);
        resultado.Bins.Sum(b => b.Frequencia).Should().Be(51);
    }

    [Fact]
    public void CalcularHistograma_ComMenosDeDezValidosOuAmplitudeNula_DeveRetornarNull()
    {
        var poucos = Enumerable.Range(1, 9)
            .Select(i => (dynamic)new Dictionary<string, object> { ["Valor"] = i * 10m })
            .ToList();
        _sut.CalcularHistograma(poucos, "Valor").Should().BeNull();

        var constante = Enumerable.Range(1, 20)
            .Select(_ => (dynamic)new Dictionary<string, object> { ["Valor"] = 42m })
            .ToList();
        _sut.CalcularHistograma(constante, "Valor").Should().BeNull();
    }

    [Fact]
    public void CalcularPareto_DeveOrdenarDecrescenteSemOutrosEMarcarVitaisAteCruzarOitentaPorCentoInclusive()
    {
        // [45, 27, 12, 8, 8] -> acumulados: 45%, 72%, 84% (cruza 80% inclusive!), 92%, 100%
        var registros = new List<dynamic>
        {
            new Dictionary<string, object> { ["Prod"] = "D", ["Valor"] = 8m },
            new Dictionary<string, object> { ["Prod"] = "A", ["Valor"] = 45m },
            new Dictionary<string, object> { ["Prod"] = "E", ["Valor"] = 8m },
            new Dictionary<string, object> { ["Prod"] = "C", ["Valor"] = 12m },
            new Dictionary<string, object> { ["Prod"] = "B", ["Valor"] = 27m },
            new Dictionary<string, object> { ["Prod"] = "Zero", ["Valor"] = 0m },
            new Dictionary<string, object> { ["Prod"] = "Negativo", ["Valor"] = -50m }
        };

        var resultado = _sut.CalcularPareto(registros, "Prod", "Valor");

        resultado.Should().NotBeNull();
        resultado!.Itens.Should().HaveCount(5);
        resultado.Itens.Select(i => i.Categoria).Should().Equal("A", "B", "C", "D", "E");
        resultado.Itens.Select(i => i.Categoria).Should().NotContain("Outros");

        resultado.Itens[0].EhVital80.Should().BeTrue();  // 45%
        resultado.Itens[1].EhVital80.Should().BeTrue();  // 72%
        resultado.Itens[2].EhVital80.Should().BeTrue();  // 84% (cruza 80% inclusive)
        resultado.Itens[3].EhVital80.Should().BeFalse(); // 92%
        resultado.Itens[4].EhVital80.Should().BeFalse(); // 100%
        resultado.Itens[4].PercentualAcumulado.Should().Be(100m);

        resultado.Metadados.TotalGeral.Should().Be(100m);
        resultado.Metadados.TotalCategorias.Should().Be(5);
        resultado.Metadados.QuantidadeVitais80.Should().Be(3);
        resultado.Metadados.ValorVitais80.Should().Be(84m);
        resultado.Metadados.PercentualValorVitais80.Should().Be(84m);
        resultado.Metadados.QuantidadeRestantes.Should().Be(2);
        resultado.Metadados.ValorRestantes.Should().Be(16m);
        resultado.Metadados.PercentualValorRestantes.Should().Be(16m);
        resultado.Metadados.IndiceCorte80.Should().Be(2);
    }

    [Fact]
    public void CalcularPareto_QuandoAtingeExatamenteOitentaPorCento_DevePararVitaisNoItemExato()
    {
        var registros = new List<dynamic>
        {
            new Dictionary<string, object> { ["Prod"] = "A", ["Valor"] = 50m },
            new Dictionary<string, object> { ["Prod"] = "B", ["Valor"] = 30m },
            new Dictionary<string, object> { ["Prod"] = "C", ["Valor"] = 10m },
            new Dictionary<string, object> { ["Prod"] = "D", ["Valor"] = 10m }
        };

        var resultado = _sut.CalcularPareto(registros, "Prod", "Valor");

        resultado.Should().NotBeNull();
        resultado!.Itens.Where(i => i.EhVital80).Select(i => i.Categoria).Should().Equal("A", "B");
        resultado.Metadados.QuantidadeVitais80.Should().Be(2);
        resultado.Metadados.PercentualValorVitais80.Should().Be(80m);
        resultado.Metadados.PercentualValorRestantes.Should().Be(20m);
    }

    [Fact]
    public void CalcularPareto_ComMenosDeTresCategoriasPositivas_DeveRetornarNull()
    {
        var registros = new List<dynamic>
        {
            new Dictionary<string, object> { ["Prod"] = "A", ["Valor"] = 100m },
            new Dictionary<string, object> { ["Prod"] = "B", ["Valor"] = 50m },
            new Dictionary<string, object> { ["Prod"] = "C", ["Valor"] = -10m }
        };

        _sut.CalcularPareto(registros, "Prod", "Valor").Should().BeNull();
    }

    [Fact]
    public void CalcularHistograma_ComMetricasDeBaixaMagnitude_DeveGerarRotulosDistintosSemColapsarEmZero()
    {
        var registros = Enumerable.Range(1, 20)
            .Select(i => (dynamic)new Dictionary<string, object> { ["Taxa"] = i * 0.0005m })
            .ToList();

        var resultado = _sut.CalcularHistograma(registros, "Taxa");

        resultado.Should().NotBeNull();
        resultado!.Bins.Select(b => b.Rotulo).Should().OnlyHaveUniqueItems();
        resultado.Bins.Select(b => b.Rotulo).Should().NotContain("0 – 0");
        resultado.Bins.Sum(b => b.Frequencia).Should().Be(20);
    }

    [Fact]
    public void CalcularPareto_QuandoTodasCategoriasSaoVitais_DeveZerarRestantesESomarCemPorCento()
    {
        var registros = new List<dynamic>
        {
            new Dictionary<string, object> { ["Prod"] = "A", ["Valor"] = 10m },
            new Dictionary<string, object> { ["Prod"] = "B", ["Valor"] = 10m },
            new Dictionary<string, object> { ["Prod"] = "C", ["Valor"] = 10m }
        };

        var resultado = _sut.CalcularPareto(registros, "Prod", "Valor");

        resultado.Should().NotBeNull();
        resultado!.Itens.Should().OnlyContain(i => i.EhVital80);
        resultado.Metadados.QuantidadeVitais80.Should().Be(3);
        resultado.Metadados.QuantidadeRestantes.Should().Be(0);
        resultado.Metadados.ValorRestantes.Should().Be(0m);
        resultado.Metadados.PercentualValorRestantes.Should().Be(0m);
        resultado.Itens.Last().PercentualAcumulado.Should().Be(100m);
    }
}
