using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Moq;
using QuiosqueBI.API.Models;
using QuiosqueBI.API.Services.Analise.Exploracao;
using QuiosqueBI.API.Services.Analise.Exploracao.Profiling;
using QuiosqueBI.API.Services.Analise.Preparacao;
using Xunit;

namespace QuiosqueBI.Tests.Services.Analise.Exploracao
{
    public class ExploracaoServiceTests
    {
        private readonly Mock<IConfiguration> _configMock;
        private readonly Mock<IPreparacaoService> _preparacaoMock;
        private readonly Mock<IProfilingService> _profilingMock;
        private readonly ExploracaoService _sut;

        public ExploracaoServiceTests()
        {
            _configMock = new Mock<IConfiguration>();
            _preparacaoMock = new Mock<IPreparacaoService>();
            _profilingMock = new Mock<IProfilingService>();

            _sut = new ExploracaoService(
                _configMock.Object,
                _preparacaoMock.Object,
                _profilingMock.Object
            );
        }

        [Fact]
        public async Task GerarInsightsIniciaisAsync_SemChaveDeApi_DeveLancarInvalidOperationException()
        {
            // Arrange
            _configMock.Setup(c => c["Gemini:ApiKey"]).Returns((string?)null);
            _profilingMock.Setup(p => p.AnalisarColunas(It.IsAny<DadosArquivo.RDadosArquivo>()))
                .Returns(new List<PerfilColuna>());

            var dados = new DadosArquivo.RDadosArquivo(new[] { "Col1" }, new List<dynamic>());

            // Act
            var act = () => _sut.GerarInsightsIniciaisAsync(dados, "Objetivo de teste");

            // Assert
            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*Chave da API do Gemini não configurada*");
        }

        [Fact]
        public async Task GerarInsightsIniciaisAsync_DeveExecutarProfilingAntesDeChamarGemini()
        {
            // Arrange
            _configMock.Setup(c => c["Gemini:ApiKey"]).Returns((string?)null);
            var dados = new DadosArquivo.RDadosArquivo(new[] { "Col1" }, new List<dynamic>());

            // Act
            try
            {
                await _sut.GerarInsightsIniciaisAsync(dados, "Objetivo de teste");
            }
            catch (InvalidOperationException)
            {
                // Esperado, pois a API key é nula
            }

            // Assert
            _profilingMock.Verify(p => p.AnalisarColunas(dados), Times.Once);
        }

        [Fact]
        public void ProcessarERefinarPlanoAnalise_ComTextoConversacionalEmVolta_DeveExtrairJsonViaRegexComSucesso()
        {
            // Arrange
            var headers = new[] { "Categoria", "Valor" };
            var perfis = new List<PerfilColuna>
            {
                new(0, "Categoria", TipoSemanticoColuna.TextoCategoria, 5, 0.2, new List<string>(), false, true),
                new(1, "Valor", TipoSemanticoColuna.NumericoMonetario, 20, 1.0, new List<string>(), true, false)
            };

            var respostaConversacional = """
                Com certeza! Aqui estão as análises recomendadas para o seu negócio:
                ```json
                [
                  {
                    "titulo_grafico": "Vendas por Categoria",
                    "tipo_grafico": "barras",
                    "indice_dimensao": 0,
                    "indice_metrica": 1
                  }
                ]
                ```
                Espero ter ajudado na tomada de decisão!
                """;

            // Act
            var resultado = _sut.ProcessarERefinarPlanoAnalise(respostaConversacional, headers, perfis);

            // Assert
            resultado.Should().NotBeNull();
            resultado.Should().HaveCount(1);
            resultado![0].titulo_grafico.Should().Be("Vendas por Categoria");
            resultado[0].tipo_grafico.Should().Be("barras");
            resultado[0].indice_dimensao.Should().Be(0);
            resultado[0].indice_metrica.Should().Be(1);
        }

        [Fact]
        public void ProcessarERefinarPlanoAnalise_ComIndiceForaDosLimites_DeveDescartarSugestaoInvalida()
        {
            // Arrange
            var headers = new[] { "Categoria", "Valor" };
            var perfis = new List<PerfilColuna>
            {
                new(0, "Categoria", TipoSemanticoColuna.TextoCategoria, 5, 0.2, new List<string>(), false, true),
                new(1, "Valor", TipoSemanticoColuna.NumericoMonetario, 20, 1.0, new List<string>(), true, false)
            };

            var respostaComIndiceInvalido = """
                [
                  {
                    "titulo_grafico": "Análise Válida",
                    "tipo_grafico": "barras",
                    "indice_dimensao": 0,
                    "indice_metrica": 1
                  },
                  {
                    "titulo_grafico": "Análise com Índice Fora",
                    "tipo_grafico": "barras",
                    "indice_dimensao": 0,
                    "indice_metrica": 99
                  }
                ]
                """;

            // Act
            var resultado = _sut.ProcessarERefinarPlanoAnalise(respostaComIndiceInvalido, headers, perfis);

            // Assert
            resultado.Should().NotBeNull();
            resultado.Should().HaveCount(1);
            resultado![0].titulo_grafico.Should().Be("Análise Válida");
        }

        [Fact]
        public void ProcessarERefinarPlanoAnalise_ComColunaIdentificadorComoMetrica_DeveRejeitarSugestao()
        {
            // Arrange
            var headers = new[] { "Categoria", "CPF_Cliente" };
            var perfis = new List<PerfilColuna>
            {
                new(0, "Categoria", TipoSemanticoColuna.TextoCategoria, 5, 0.2, new List<string>(), false, true),
                new(1, "CPF_Cliente", TipoSemanticoColuna.TextoIdentificador, 20, 1.0, new List<string> { "[Anonimizado LGPD]" }, false, false)
            };

            var respostaComMetricaProibida = """
                [
                  {
                    "titulo_grafico": "Soma de CPFs (Alucinação)",
                    "tipo_grafico": "barras",
                    "indice_dimensao": 0,
                    "indice_metrica": 1
                  }
                ]
                """;

            // Act
            var resultado = _sut.ProcessarERefinarPlanoAnalise(respostaComMetricaProibida, headers, perfis);

            // Assert
            resultado.Should().BeNull();
        }

        [Fact]
        public void ProcessarERefinarPlanoAnalise_ComTipoGraficoInvalido_DeveAplicarFallbackParaBarras()
        {
            // Arrange
            var headers = new[] { "Categoria", "Valor" };
            var perfis = new List<PerfilColuna>
            {
                new(0, "Categoria", TipoSemanticoColuna.TextoCategoria, 5, 0.2, new List<string>(), false, true),
                new(1, "Valor", TipoSemanticoColuna.NumericoMonetario, 20, 1.0, new List<string>(), true, false)
            };

            var respostaComGraficoEstranho = """
                [
                  {
                    "titulo_grafico": "Gráfico Radar Desconhecido",
                    "tipo_grafico": "radar",
                    "indice_dimensao": 0,
                    "indice_metrica": 1
                  }
                ]
                """;

            // Act
            var resultado = _sut.ProcessarERefinarPlanoAnalise(respostaComGraficoEstranho, headers, perfis);

            // Assert
            resultado.Should().NotBeNull();
            resultado![0].tipo_grafico.Should().Be("barras");
        }

        [Theory]
        [InlineData(TipoSemanticoColuna.TextoLivre)]
        [InlineData(TipoSemanticoColuna.TextoCategoria)]
        [InlineData(TipoSemanticoColuna.DataTemporal)]
        public void ProcessarERefinarPlanoAnalise_ComMetricaNaoNumerica_DeveRejeitarSugestao(TipoSemanticoColuna tipoInvalido)
        {
            var headers = new[] { "Categoria", "ColunaInvalida" };
            var perfis = new List<PerfilColuna>
            {
                new(0, "Categoria", TipoSemanticoColuna.TextoCategoria, 5, 0.2, new List<string>(), false, true),
                new(1, "ColunaInvalida", tipoInvalido, 10, 0.5, new List<string>(), false, false)
            };

            var json = """
                [
                  {
                    "titulo_grafico": "Metrica Inválida",
                    "tipo_grafico": "barras",
                    "indice_dimensao": 0,
                    "indice_metrica": 1
                  }
                ]
                """;

            var resultado = _sut.ProcessarERefinarPlanoAnalise(json, headers, perfis);

            resultado.Should().BeNull();
        }

        [Fact]
        public void ProcessarERefinarPlanoAnalise_ComTipoGraficoMaiusculoEEspacos_DeveNormalizar()
        {
            var headers = new[] { "Data", "Valor" };
            var perfis = new List<PerfilColuna>
            {
                new(0, "Data", TipoSemanticoColuna.DataTemporal, 5, 0.5, new List<string>(), false, true),
                new(1, "Valor", TipoSemanticoColuna.NumericoMonetario, 10, 1.0, new List<string>(), true, false)
            };

            var json = """
                [
                  {
                    "titulo_grafico": "Evolução",
                    "tipo_grafico": "  LiNhA  ",
                    "indice_dimensao": 0,
                    "indice_metrica": 1
                  }
                ]
                """;

            var resultado = _sut.ProcessarERefinarPlanoAnalise(json, headers, perfis);

            resultado.Should().NotBeNull();
            resultado![0].tipo_grafico.Should().Be("linha");
        }

        [Fact]
        public void ProcessarERefinarPlanoAnalise_ComFunil_DeveAplicarFallbackParaBarras()
        {
            var headers = new[] { "Etapa", "Valor" };
            var perfis = new List<PerfilColuna>
            {
                new(0, "Etapa", TipoSemanticoColuna.TextoCategoria, 4, 0.4, new List<string>(), false, true),
                new(1, "Valor", TipoSemanticoColuna.NumericoMonetario, 10, 1.0, new List<string>(), true, false)
            };

            var json = """
                [
                  {
                    "titulo_grafico": "Funil não suportado",
                    "tipo_grafico": "funil",
                    "indice_dimensao": 0,
                    "indice_metrica": 1
                  }
                ]
                """;

            var resultado = _sut.ProcessarERefinarPlanoAnalise(json, headers, perfis);

            resultado.Should().NotBeNull();
            resultado![0].tipo_grafico.Should().Be("barras");
        }

        [Fact]
        public void AgregarEConsolidarDados_DimensaoTemporalCurta_DeveOrdenarCronologicamente()
        {
            _preparacaoMock.Setup(p => p.ConverterParaDecimal(It.IsAny<object>()))
                .Returns<object>(v => Convert.ToDecimal(v));

            var registros = new List<dynamic>
            {
                new Dictionary<string, object> { ["Data"] = "15/03/2025", ["Valor"] = 300m },
                new Dictionary<string, object> { ["Data"] = "02/01/2025", ["Valor"] = 100m },
                new Dictionary<string, object> { ["Data"] = "20/02/2025", ["Valor"] = 200m }
            };

            var resultado = _sut.AgregarEConsolidarDados(registros, "Data", "Valor", ehDimensaoTemporal: true);

            resultado.Select(x => x.Categoria).Should().Equal("02/01/2025", "20/02/2025", "15/03/2025");
        }

        [Fact]
        public void AgregarEConsolidarDados_DimensaoTemporalLonga_DeveAgruparPorMesAnoOrdenado()
        {
            _preparacaoMock.Setup(p => p.ConverterParaDecimal(It.IsAny<object>()))
                .Returns<object>(v => Convert.ToDecimal(v));

            var registros = new List<dynamic>();
            var inicio = new DateTime(2025, 1, 1);
            for (int i = 0; i < 45; i++)
            {
                registros.Add(new Dictionary<string, object>
                {
                    ["Data"] = inicio.AddDays(i).ToString("yyyy-MM-dd"),
                    ["Valor"] = 10m
                });
            }

            var resultado = _sut.AgregarEConsolidarDados(registros, "Data", "Valor", ehDimensaoTemporal: true);

            resultado.Select(x => x.Categoria).Should().Equal("01/2025", "02/2025");
            resultado[0].Valor.Should().Be(310m);
            resultado[1].Valor.Should().Be(140m);
        }

        [Fact]
        public void AgregarEConsolidarDados_DimensaoCategoricaComMaisDeSeteItens_DeveAplicarTopSeteComOutros()
        {
            _preparacaoMock.Setup(p => p.ConverterParaDecimal(It.IsAny<object>()))
                .Returns<object>(v => Convert.ToDecimal(v));

            var registros = new List<dynamic>();
            for (int i = 1; i <= 10; i++)
            {
                registros.Add(new Dictionary<string, object>
                {
                    ["Produto"] = $"Prod_{i}",
                    ["Valor"] = i * 10m
                });
            }

            var resultado = _sut.AgregarEConsolidarDados(registros, "Produto", "Valor", ehDimensaoTemporal: false);

            resultado.Should().HaveCount(8);
            resultado[0].Categoria.Should().Be("Prod_10");
            resultado[6].Categoria.Should().Be("Prod_4");
            resultado[7].Categoria.Should().Be("Outros");
            resultado[7].Valor.Should().Be(60m); // 10 + 20 + 30
        }

        [Fact]
        public void MontarPromptPlanoAnalise_ComTodosPerfisSemanticos_DeveIncluirPapeisContextoESchemaJson()
        {
            // Arrange
            var perfis = new List<PerfilColuna>
            {
                new(0, "id_pedido", TipoSemanticoColuna.TextoIdentificador, 50, 1.0, new List<string> { "[Anonimizado LGPD]" }, false, false),
                new(1, "data_venda", TipoSemanticoColuna.DataTemporal, 20, 0.4, new List<string> { "2025-01-01" }, false, true),
                new(2, "categoria", TipoSemanticoColuna.TextoCategoria, 5, 0.1, new List<string> { "Bebidas", "Salgados" }, false, true),
                new(3, "quantidade", TipoSemanticoColuna.NumericoQuantidade, 10, 0.2, new List<string> { "1", "2" }, true, false),
                new(4, "valor_total", TipoSemanticoColuna.NumericoMonetario, 40, 0.8, new List<string> { "R$ 25,00" }, true, false),
                new(5, "observacao", TipoSemanticoColuna.TextoLivre, 30, 0.6, new List<string>(), false, false)
            };

            // Act
            var prompt = _sut.MontarPromptPlanoAnalise(perfis, "Analisar vendas do semestre.");

            // Assert
            prompt.Should().StartWith("Você é um motor analítico e planejador de Business Intelligence (BI).");
            prompt.Should().Contain("\"Analisar vendas do semestre.\"");
            prompt.Should().Contain("- Coluna [0]: \"id_pedido\" | Papel: Identificador/Código/Chave [REGRA CRÍTICA: NUNCA USAR COMO MÉTRICA DE SOMA] | Exemplos: [\"[Anonimizado LGPD]\"]");
            prompt.Should().Contain("- Coluna [1]: \"data_venda\" | Papel: Dimensão Temporal (Data/Período) | Exemplos: [\"2025-01-01\"]");
            prompt.Should().Contain("- Coluna [2]: \"categoria\" | Papel: Dimensão Categórica (Valores únicos na amostra: 5) | Exemplos: [\"Bebidas\", \"Salgados\"]");
            prompt.Should().Contain("- Coluna [3]: \"quantidade\" | Papel: Métrica Numérica (Quantidade/Contagem) | Exemplos: [\"1\", \"2\"]");
            prompt.Should().Contain("- Coluna [4]: \"valor_total\" | Papel: Métrica Numérica (Moeda/Financeiro) | Exemplos: [\"R$ 25,00\"]");
            prompt.Should().Contain("- Coluna [5]: \"observacao\" | Papel: Texto Livre/Narrativo (Não recomendado para agrupamento) | Exemplos: [nenhum]");
            prompt.Should().Contain("\"indice_dimensao\": <numero_do_indice_da_dimensao>");
            prompt.Should().Contain("\"indice_metrica\": <numero_do_indice_da_metrica>");
            prompt.Should().EndWith("]");
        }
    }
}
