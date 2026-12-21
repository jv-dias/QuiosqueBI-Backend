using System.Dynamic;
using System.Globalization;
using System.Text.RegularExpressions;
using QuiosqueBI.API.Models;

namespace QuiosqueBI.API.Services.Analise.Preparacao
{
    public class PreparacaoService : IPreparacaoService
    {
        public DadosArquivo.RDadosArquivo PrepararDados(DadosArquivo.RDadosArquivo dadosDoArquivo)
        {
            if (dadosDoArquivo == null)
            {
                throw new ArgumentNullException(nameof(dadosDoArquivo));
            }

            // 1. Sanitizar cabeçalhos (Headers)
            var headersBrutos = dadosDoArquivo.Headers ?? Array.Empty<string>();
            var headersLimpos = new string[headersBrutos.Length];
            var cabecalhosVistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < headersBrutos.Length; i++)
            {
                var h = headersBrutos[i]?.Replace('\u00A0', ' ').Trim() ?? string.Empty;
                h = Regex.Replace(h, @"[\r\n\t]+", " ").Trim();

                if (string.IsNullOrWhiteSpace(h))
                {
                    h = $"Coluna_{i + 1}";
                }

                // Garantir nomes únicos de cabeçalho
                var nomeBase = h;
                var sufixo = 2;
                while (cabecalhosVistos.Contains(h))
                {
                    h = $"{nomeBase}_{sufixo++}";
                }

                cabecalhosVistos.Add(h);
                headersLimpos[i] = h;
            }

            // 2. Sanitizar registros e descartar linhas 100% vazias
            var recordsBrutos = dadosDoArquivo.Records;
            if (recordsBrutos == null)
            {
                return new DadosArquivo.RDadosArquivo(headersLimpos, Enumerable.Empty<dynamic>());
            }

            var recordsLimpos = new List<dynamic>();

            foreach (var registro in recordsBrutos)
            {
                if (registro == null) continue;

                var dictOriginal = registro as IDictionary<string, object>;
                if (dictOriginal == null) continue;

                bool linhaPossuiDados = false;
                var novoRegistro = new ExpandoObject() as IDictionary<string, object>;

                for (int i = 0; i < headersBrutos.Length; i++)
                {
                    var headerOriginal = headersBrutos[i];
                    var headerLimpo = headersLimpos[i];

                    object? valorOriginal = null;
                    if (dictOriginal.ContainsKey(headerOriginal))
                    {
                        valorOriginal = dictOriginal[headerOriginal];
                    }
                    else if (dictOriginal.ContainsKey(headerLimpo))
                    {
                        valorOriginal = dictOriginal[headerLimpo];
                    }

                    if (valorOriginal != null)
                    {
                        if (valorOriginal is string str)
                        {
                            var strLimpa = Regex.Replace(str.Replace('\u00A0', ' '), @"[\r\n\t]+", " ").Trim();
                            if (!string.IsNullOrWhiteSpace(strLimpa))
                            {
                                linhaPossuiDados = true;
                                novoRegistro[headerLimpo] = strLimpa;
                            }
                            else
                            {
                                novoRegistro[headerLimpo] = "Não Identificado";
                            }
                        }
                        else
                        {
                            linhaPossuiDados = true;
                            novoRegistro[headerLimpo] = valorOriginal;
                        }
                    }
                    else
                    {
                        novoRegistro[headerLimpo] = "Não Identificado";
                    }
                }

                if (linhaPossuiDados)
                {
                    recordsLimpos.Add(novoRegistro);
                }
            }

            return new DadosArquivo.RDadosArquivo(headersLimpos, recordsLimpos);
        }

        public decimal ConverterParaDecimal(object? valor)
        {
            return TentarConverterParaDecimal(valor, out var resultado) ? resultado : 0m;
        }

        public bool TentarConverterParaDecimal(object? valor, out decimal resultado)
        {
            resultado = 0m;
            if (valor == null) return false;

            switch (valor)
            {
                case decimal m:
                    resultado = m;
                    return true;
                case int i:
                    resultado = i;
                    return true;
                case long l:
                    resultado = l;
                    return true;
                case short s:
                    resultado = s;
                    return true;
                case byte b:
                    resultado = b;
                    return true;
                case sbyte sb:
                    resultado = sb;
                    return true;
                case uint ui:
                    resultado = ui;
                    return true;
                case ulong ul:
                    resultado = ul;
                    return true;
                case ushort us:
                    resultado = us;
                    return true;
                case double d:
                    if (double.IsNaN(d) || double.IsInfinity(d))
                    {
                        return false;
                    }
                    try
                    {
                        resultado = Convert.ToDecimal(d);
                        return true;
                    }
                    catch (OverflowException)
                    {
                        resultado = 0m;
                        return false;
                    }
                case float f:
                    if (float.IsNaN(f) || float.IsInfinity(f))
                    {
                        return false;
                    }
                    try
                    {
                        resultado = Convert.ToDecimal(f);
                        return true;
                    }
                    catch (OverflowException)
                    {
                        resultado = 0m;
                        return false;
                    }
                case bool:
                case DateTime:
                case DateTimeOffset:
                    return false;
            }

            var texto = valor.ToString()?.Replace('\u00A0', ' ').Trim();
            if (string.IsNullOrWhiteSpace(texto)) return false;

            // Rejeita o marcador textual padrão de célula ausente sem imputar zero
            if (string.Equals(texto, "Não Identificado", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // Detectar pista de moeda antes da limpeza para resolver separador de milhar único (ex.: "R$ 1.500", "$1,500")
            var ehMoedaBr = texto.Contains("R$", StringComparison.OrdinalIgnoreCase) ||
                            texto.Contains("BRL", StringComparison.OrdinalIgnoreCase);
            var ehMoedaUs = !ehMoedaBr &&
                            (texto.Contains('$') || texto.Contains("USD", StringComparison.OrdinalIgnoreCase));

            // Detectar notação contábil com parênteses: (1.500,00), (R$ 1.500,50) ou (1500)
            var isNegativo = false;
            var sinalExplicitoEncontrado = false;
            if (texto.StartsWith("(") && texto.EndsWith(")"))
            {
                isNegativo = true;
                texto = texto.Substring(1, texto.Length - 2).Trim();
            }

            if (texto.StartsWith("-"))
            {
                isNegativo = !isNegativo;
                sinalExplicitoEncontrado = true;
                texto = texto.Substring(1).Trim();
            }
            else if (texto.StartsWith("+"))
            {
                sinalExplicitoEncontrado = true;
                texto = texto.Substring(1).Trim();
            }

            // Remover símbolos monetários, percentuais e códigos de moeda
            texto = texto
                .Replace("R$", "", StringComparison.OrdinalIgnoreCase)
                .Replace("$", "")
                .Replace("€", "")
                .Replace("£", "")
                .Replace("%", "")
                .Replace("BRL", "", StringComparison.OrdinalIgnoreCase)
                .Replace("USD", "", StringComparison.OrdinalIgnoreCase)
                .Trim();

            // Também suporta notação contábil após o símbolo de moeda: R$ (1.500,50) ou $ (1,500.50)
            if (texto.StartsWith("(") && texto.EndsWith(")"))
            {
                isNegativo = !isNegativo;
                texto = texto.Substring(1, texto.Length - 2).Trim();
            }

            if (!sinalExplicitoEncontrado)
            {
                if (texto.StartsWith("-"))
                {
                    isNegativo = !isNegativo;
                    texto = texto.Substring(1).Trim();
                }
                else if (texto.StartsWith("+"))
                {
                    texto = texto.Substring(1).Trim();
                }
            }

            if (string.IsNullOrWhiteSpace(texto)) return false;

            // Analisar separadores de milhar e decimal
            var temVirgula = texto.Contains(',');
            var temPonto = texto.Contains('.');

            if (temVirgula && temPonto)
            {
                var ultimoPonto = texto.LastIndexOf('.');
                var ultimaVirgula = texto.LastIndexOf(',');

                if (ultimaVirgula > ultimoPonto)
                {
                    if (texto.Count(c => c == ',') > 1) return false;
                    // Formato pt-BR: 1.500.000,50 -> remove ponto de milhar e troca vírgula decimal por ponto
                    texto = texto.Replace(".", "").Replace(",", ".");
                }
                else
                {
                    if (texto.Count(c => c == '.') > 1) return false;
                    // Formato en-US: 1,500,000.50 -> remove vírgula de milhar
                    texto = texto.Replace(",", "");
                }
            }
            else if (temVirgula)
            {
                var totalVirgulas = texto.Count(c => c == ',');
                if (totalVirgulas > 1)
                {
                    if (!Regex.IsMatch(texto, @"^\d{1,3}(,\d{3})+$")) return false;
                    // Múltiplas vírgulas: milhar sem decimal (ex: 1,000,000)
                    texto = texto.Replace(",", "");
                }
                else if (ehMoedaUs && Regex.IsMatch(texto, @"^[1-9]\d{0,2},\d{3}$"))
                {
                    // Moeda en-US com milhar sem centavos (ex: $1,500)
                    texto = texto.Replace(",", "");
                }
                else
                {
                    // Única vírgula: separador decimal pt-BR (ex: 1500,50 ou 12,34)
                    texto = texto.Replace(",", ".");
                }
            }
            else if (temPonto)
            {
                var totalPontos = texto.Count(c => c == '.');
                if (totalPontos > 1)
                {
                    if (!Regex.IsMatch(texto, @"^\d{1,3}(\.\d{3})+$")) return false;
                    // Múltiplos pontos: milhar pt-BR (ex: 1.000.000)
                    texto = texto.Replace(".", "");
                }
                else if (ehMoedaBr && Regex.IsMatch(texto, @"^[1-9]\d{0,2}\.\d{3}$"))
                {
                    // Moeda pt-BR com milhar sem centavos (ex: R$ 1.500)
                    texto = texto.Replace(".", "");
                }
            }

            const NumberStyles estilo = NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;
            if (decimal.TryParse(texto, estilo, CultureInfo.InvariantCulture, out var resultadoDecimal))
            {
                resultado = isNegativo ? -resultadoDecimal : resultadoDecimal;
                return true;
            }

            return false;
        }
    }
}
