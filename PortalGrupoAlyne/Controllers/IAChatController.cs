using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PortalGrupoAlyne.Data;
using PortalGrupoAlyne.Model;
using Dapper;
using MySqlConnector;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Net;
using System.Globalization;

namespace PortalGrupoAlyne.Controllers
{
    [Route("api/ia")]
    [ApiController]
    public class IAChatController : ControllerBase
    {
        private readonly DataContext _context;
        private readonly IConfiguration _configuration;
        private readonly IHttpClientFactory _httpClientFactory;

        public IAChatController(DataContext context, IConfiguration configuration, IHttpClientFactory httpClientFactory)
        {
            _context = context;
            _configuration = configuration;
            _httpClientFactory = httpClientFactory;
        }

        public class IAChatRequest
        {
            public string Message { get; set; } = "";
            public int? UserId { get; set; }
        }

        public class IAChatResponse
        {
            public string Reply { get; set; } = "";
            public long? SessionId { get; set; }
        }

        private sealed class LlmMessage
        {
            [JsonPropertyName("role")]
            public string Role { get; set; } = "";

            [JsonPropertyName("content")]
            public string Content { get; set; } = "";
        }

        private sealed class LlmChatCompletionsRequest
        {
            [JsonPropertyName("model")]
            public string Model { get; set; } = "";

            [JsonPropertyName("messages")]
            public List<LlmMessage> Messages { get; set; } = new();

            [JsonPropertyName("temperature")]
            public double Temperature { get; set; } = 0.2;

            [JsonPropertyName("max_tokens")]
            public int MaxTokens { get; set; } = 400;
        }

        private sealed class LlmChatCompletionsResponse
        {
            [JsonPropertyName("choices")]
            public List<LlmChoice> Choices { get; set; } = new();
        }

        private sealed class LlmChoice
        {
            [JsonPropertyName("message")]
            public LlmMessage? Message { get; set; }
        }

        private sealed class GeminiPart
        {
            [JsonPropertyName("text")]
            public string Text { get; set; } = "";
        }

        private sealed class GeminiContent
        {
            [JsonPropertyName("role")]
            public string Role { get; set; } = "";

            [JsonPropertyName("parts")]
            public List<GeminiPart> Parts { get; set; } = new();
        }

        private sealed class GeminiSystemInstruction
        {
            [JsonPropertyName("parts")]
            public List<GeminiPart> Parts { get; set; } = new();
        }

        private sealed class GeminiGenerationConfig
        {
            [JsonPropertyName("temperature")]
            public double Temperature { get; set; } = 0.2;

            [JsonPropertyName("maxOutputTokens")]
            public int MaxOutputTokens { get; set; } = 400;
        }

        private sealed class GeminiGenerateContentRequest
        {
            [JsonPropertyName("systemInstruction")]
            public GeminiSystemInstruction? SystemInstruction { get; set; }

            [JsonPropertyName("contents")]
            public List<GeminiContent> Contents { get; set; } = new();

            [JsonPropertyName("generationConfig")]
            public GeminiGenerationConfig GenerationConfig { get; set; } = new();
        }

        private sealed class GeminiGenerateContentResponse
        {
            [JsonPropertyName("candidates")]
            public List<GeminiCandidate> Candidates { get; set; } = new();
        }

        private sealed class GeminiCandidate
        {
            [JsonPropertyName("content")]
            public GeminiContent? Content { get; set; }
        }

        private sealed class IaDbConfig
        {
            public string? IaProvider { get; set; }
            public string? IaApiKey { get; set; }
            public string? IaModel { get; set; }
            public string? IaGeminiBaseUrl { get; set; }
            public string? IaSystemPrompt { get; set; }
        }

        private string GetConfig(string key, string fallbackEnv = "")
        {
            var v = (_configuration[key] ?? "").Trim();
            if (v.Length > 0) return v;
            if (!string.IsNullOrWhiteSpace(fallbackEnv))
            {
                var e = (Environment.GetEnvironmentVariable(fallbackEnv) ?? "").Trim();
                if (e.Length > 0) return e;
            }
            return "";
        }

        private static string NormalizeUrl(string url)
        {
            var u = (url ?? "").Trim();
            if (u.EndsWith("/")) u = u.TrimEnd('/');
            return u;
        }

        private static string ExtractProviderError(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            try
            {
                using var doc = JsonDocument.Parse(raw);
                if (doc.RootElement.ValueKind != JsonValueKind.Object) return "";

                if (doc.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object)
                {
                    var status = error.TryGetProperty("status", out var st) ? (st.GetString() ?? "") : "";
                    var message = error.TryGetProperty("message", out var msg) ? (msg.GetString() ?? "") : "";
                    var code = error.TryGetProperty("code", out var cd) && cd.ValueKind == JsonValueKind.Number ? cd.GetInt32().ToString() : "";

                    var parts = new List<string>();
                    if (!string.IsNullOrWhiteSpace(status)) parts.Add(status.Trim());
                    if (!string.IsNullOrWhiteSpace(code)) parts.Add(code.Trim());
                    var head = parts.Count > 0 ? string.Join(" ", parts) : "";

                    var text = (message ?? "").Trim();
                    if (text.Length > 240) text = text.Substring(0, 240);
                    if (string.IsNullOrWhiteSpace(head)) return text;
                    if (string.IsNullOrWhiteSpace(text)) return head;
                    return head + ": " + text;
                }
            }
            catch
            {
            }

            return "";
        }

        private static bool IsGeminiModelNotFound(string raw)
        {
            var err = ExtractProviderError(raw);
            if (string.IsNullOrWhiteSpace(err)) return false;
            return err.Contains("NOT_FOUND", StringComparison.OrdinalIgnoreCase)
                && err.Contains("models/", StringComparison.OrdinalIgnoreCase);
        }

        private async Task<string?> ResolveGeminiModelAsync(string apiKey, string geminiBaseUrl, CancellationToken ct)
        {
            try
            {
                var url = $"{NormalizeUrl(geminiBaseUrl)}/models?key={Uri.EscapeDataString(apiKey)}";
                var client = _httpClientFactory.CreateClient();
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);
                using var resp = await client.SendAsync(req, ct);
                var raw = await resp.Content.ReadAsStringAsync(ct);
                if (!resp.IsSuccessStatusCode) return null;

                using var doc = JsonDocument.Parse(raw);
                if (!doc.RootElement.TryGetProperty("models", out var models) || models.ValueKind != JsonValueKind.Array) return null;

                string? pick = null;
                string? pickAny = null;

                foreach (var m in models.EnumerateArray())
                {
                    if (!m.TryGetProperty("name", out var nameEl) || nameEl.ValueKind != JsonValueKind.String) continue;
                    var name = (nameEl.GetString() ?? "").Trim();
                    if (name.Length == 0) continue;

                    var supports = false;
                    if (m.TryGetProperty("supportedGenerationMethods", out var methods) && methods.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var method in methods.EnumerateArray())
                        {
                            if (method.ValueKind == JsonValueKind.String && string.Equals(method.GetString(), "generateContent", StringComparison.OrdinalIgnoreCase))
                            {
                                supports = true;
                                break;
                            }
                        }
                    }

                    if (!supports) continue;
                    if (pickAny == null) pickAny = name;
                    if (name.Contains("flash", StringComparison.OrdinalIgnoreCase))
                    {
                        pick = name;
                        break;
                    }
                }

                return pick ?? pickAny;
            }
            catch
            {
                return null;
            }
        }

        private async Task<(bool ok, HttpStatusCode status, string raw, string text)> CallGeminiGenerateContentAsync(
            string apiKey,
            string geminiBaseUrl,
            string model,
            string systemPrompt,
            List<LlmMessage> history,
            string userMessage,
            CancellationToken ct)
        {
            var geminiModel = model.StartsWith("models/", StringComparison.OrdinalIgnoreCase) ? model : $"models/{model}";
            var url = $"{NormalizeUrl(geminiBaseUrl)}/{geminiModel}:generateContent?key={Uri.EscapeDataString(apiKey)}";

            var contents = new List<GeminiContent>();
            if (history != null && history.Count > 0)
            {
                foreach (var m in history)
                {
                    var role = (m.Role ?? "").Trim().ToLowerInvariant();
                    if (role != "user" && role != "assistant") continue;
                    contents.Add(new GeminiContent
                    {
                        Role = role == "assistant" ? "model" : "user",
                        Parts = new List<GeminiPart> { new GeminiPart { Text = m.Content ?? "" } }
                    });
                }
            }
            contents.Add(new GeminiContent
            {
                Role = "user",
                Parts = new List<GeminiPart> { new GeminiPart { Text = userMessage } }
            });

            var reqGemini = new GeminiGenerateContentRequest
            {
                SystemInstruction = new GeminiSystemInstruction
                {
                    Parts = new List<GeminiPart> { new GeminiPart { Text = systemPrompt } }
                },
                Contents = contents
            };

            var clientGemini = _httpClientFactory.CreateClient();
            using var httpReqGemini = new HttpRequestMessage(HttpMethod.Post, url);
            httpReqGemini.Content = new StringContent(JsonSerializer.Serialize(reqGemini), Encoding.UTF8, "application/json");
            httpReqGemini.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);
            using var respGemini = await clientGemini.SendAsync(httpReqGemini, ct);
            var rawGemini = await respGemini.Content.ReadAsStringAsync(ct);
            if (!respGemini.IsSuccessStatusCode)
            {
                return (false, respGemini.StatusCode, rawGemini, "");
            }

            GeminiGenerateContentResponse? parsedGemini = null;
            try
            {
                parsedGemini = JsonSerializer.Deserialize<GeminiGenerateContentResponse>(rawGemini);
            }
            catch
            {
            }

            var text = parsedGemini?.Candidates?.FirstOrDefault()?.Content?.Parts?.FirstOrDefault()?.Text ?? "";
            text = (text ?? "").Trim();
            return (true, respGemini.StatusCode, rawGemini, text);
        }

        private async Task<IaDbConfig?> TryLoadIaConfigFromDbAsync(CancellationToken ct)
        {
            try
            {
                var connStr = (_configuration.GetConnectionString("DefaultConnection") ?? "").Trim();
                if (string.IsNullOrWhiteSpace(connStr)) return null;

                await using var con = new MySqlConnection(connStr);
                await con.OpenAsync(ct);

                var cfg = await con.QueryFirstOrDefaultAsync<IaDbConfig>(
                    new CommandDefinition(
                        @"SELECT IaProvider, IaApiKey, IaModel, IaGeminiBaseUrl, IaSystemPrompt
                          FROM Configuracao
                          WHERE Id = 1
                          LIMIT 1",
                        cancellationToken: ct));

                if (cfg == null) return null;
                if (string.IsNullOrWhiteSpace(cfg.IaApiKey) && string.IsNullOrWhiteSpace(cfg.IaProvider) && string.IsNullOrWhiteSpace(cfg.IaModel)) return null;
                return cfg;
            }
            catch
            {
                return null;
            }
        }

        private async Task<string> GenerateReplyAsync(List<LlmMessage> history, string userMessage, CancellationToken ct)
        {
            var dbCfg = await TryLoadIaConfigFromDbAsync(ct);

            var apiKey =
                (dbCfg?.IaApiKey ?? "").Trim();
            if (string.IsNullOrWhiteSpace(apiKey)) apiKey = GetConfig("IA:ApiKey", "IA_API_KEY");
            if (string.IsNullOrWhiteSpace(apiKey)) apiKey = (Environment.GetEnvironmentVariable("OPENAI_API_KEY") ?? "").Trim();
            if (string.IsNullOrWhiteSpace(apiKey)) apiKey = (Environment.GetEnvironmentVariable("GEMINI_API_KEY") ?? "").Trim();

            var provider =
                (dbCfg?.IaProvider ?? "").Trim();
            if (string.IsNullOrWhiteSpace(provider)) provider = GetConfig("IA:Provider", "IA_PROVIDER");

            var model =
                (dbCfg?.IaModel ?? "").Trim();
            if (string.IsNullOrWhiteSpace(model)) model = GetConfig("IA:Model", "IA_MODEL");

            if (string.IsNullOrWhiteSpace(provider))
            {
                provider = apiKey.StartsWith("AIza", StringComparison.OrdinalIgnoreCase) ? "gemini" : "openai";
            }

            if (string.IsNullOrWhiteSpace(model))
            {
                model = string.Equals(provider, "gemini", StringComparison.OrdinalIgnoreCase) ? "gemini-1.5-flash" : "gpt-4o-mini";
            }

            var completionsUrl = GetConfig("IA:ChatCompletionsUrl", "IA_CHAT_COMPLETIONS_URL");
            var baseUrl = GetConfig("IA:BaseUrl", "IA_BASE_URL");
            if (string.IsNullOrWhiteSpace(baseUrl)) baseUrl = "https://api.openai.com/v1";
            if (string.IsNullOrWhiteSpace(completionsUrl))
            {
                completionsUrl = $"{NormalizeUrl(baseUrl)}/chat/completions";
            }

            if (string.IsNullOrWhiteSpace(apiKey))
            {
                return "A IA ainda não foi configurada no servidor (chave ausente).";
            }

            var headerName = GetConfig("IA:ApiKeyHeader", "IA_API_KEY_HEADER");
            if (string.IsNullOrWhiteSpace(headerName)) headerName = "Authorization";

            var systemPrompt =
                (dbCfg?.IaSystemPrompt ?? "").Trim();
            if (string.IsNullOrWhiteSpace(systemPrompt)) systemPrompt = GetConfig("IA:SystemPrompt", "IA_SYSTEM_PROMPT");
            if (string.IsNullOrWhiteSpace(systemPrompt))
            {
                systemPrompt =
                    "Você é o Botinho da Alyne, um assistente para o portal PGA. " +
                    "Responda sempre em português do Brasil, com clareza e objetividade. " +
                    "Se faltar contexto, faça perguntas curtas. " +
                    "Não invente dados; quando não souber, diga que não tem essa informação.";
            }

            if (string.Equals(provider, "gemini", StringComparison.OrdinalIgnoreCase))
            {
                var geminiBaseUrl =
                    (dbCfg?.IaGeminiBaseUrl ?? "").Trim();
                if (string.IsNullOrWhiteSpace(geminiBaseUrl)) geminiBaseUrl = GetConfig("IA:GeminiBaseUrl", "IA_GEMINI_BASE_URL");
                if (string.IsNullOrWhiteSpace(geminiBaseUrl)) geminiBaseUrl = "https://generativelanguage.googleapis.com/v1beta";

                var first = await CallGeminiGenerateContentAsync(apiKey, geminiBaseUrl, model, systemPrompt, history, userMessage, ct);
                if (first.ok)
                {
                    if (first.text.Length == 0) return "Não consegui responder agora. Tenta novamente.";
                    return first.text;
                }

                if (first.status == HttpStatusCode.NotFound && IsGeminiModelNotFound(first.raw))
                {
                    var resolved = await ResolveGeminiModelAsync(apiKey, geminiBaseUrl, ct);
                    if (!string.IsNullOrWhiteSpace(resolved))
                    {
                        var second = await CallGeminiGenerateContentAsync(apiKey, geminiBaseUrl, resolved, systemPrompt, history, userMessage, ct);
                        if (second.ok)
                        {
                            if (second.text.Length == 0) return "Não consegui responder agora. Tenta novamente.";
                            return second.text;
                        }
                        first = second;
                    }
                }

                var details = ExtractProviderError(first.raw);
                if (string.IsNullOrWhiteSpace(details))
                {
                    details = first.raw.Trim();
                    if (details.Length > 200) details = details.Substring(0, 200);
                }
                return $"Gemini indisponível (HTTP {(int)first.status}). {details}".Trim();
            }

            var messages = new List<LlmMessage>
            {
                new LlmMessage { Role = "system", Content = systemPrompt }
            };

            if (history != null && history.Count > 0)
            {
                messages.AddRange(history);
            }

            messages.Add(new LlmMessage { Role = "user", Content = userMessage });

            var req = new LlmChatCompletionsRequest
            {
                Model = model,
                Messages = messages
            };

            var client = _httpClientFactory.CreateClient();
            using var httpReq = new HttpRequestMessage(HttpMethod.Post, completionsUrl);
            httpReq.Content = new StringContent(JsonSerializer.Serialize(req), Encoding.UTF8, "application/json");

            if (string.Equals(headerName, "Authorization", StringComparison.OrdinalIgnoreCase))
            {
                httpReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            }
            else
            {
                httpReq.Headers.TryAddWithoutValidation(headerName, apiKey);
            }

            using var resp = await client.SendAsync(httpReq, ct);
            var raw = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                var details = ExtractProviderError(raw);
                if (string.IsNullOrWhiteSpace(details))
                {
                    details = raw.Trim();
                    if (details.Length > 200) details = details.Substring(0, 200);
                }
                return $"IA indisponível (HTTP {(int)resp.StatusCode}). {details}".Trim();
            }

            LlmChatCompletionsResponse? parsed = null;
            try
            {
                parsed = JsonSerializer.Deserialize<LlmChatCompletionsResponse>(raw);
            }
            catch
            {
            }

            var content = parsed?.Choices?.FirstOrDefault()?.Message?.Content ?? "";
            content = (content ?? "").Trim();
            if (content.Length == 0) return "Não consegui responder agora. Tenta novamente.";
            return content;
        }

        private static string FormatMoney(decimal v)
        {
            return string.Format(new CultureInfo("pt-BR"), "{0:C}", v);
        }

        private static int GetMonthOrder(string? month)
        {
            var m = (month ?? "").Trim().ToUpperInvariant();
            if (m.Length == 0) return 99;

            if (m == "JAN" || m == "JAN." || m == "1" || m == "01") return 1;
            if (m == "FEV" || m == "FEV." || m == "2" || m == "02") return 2;
            if (m == "MAR" || m == "MAR." || m == "3" || m == "03") return 3;
            if (m == "ABR" || m == "ABR." || m == "4" || m == "04") return 4;
            if (m == "MAI" || m == "MAI." || m == "5" || m == "05") return 5;
            if (m == "JUN" || m == "JUN." || m == "6" || m == "06") return 6;
            if (m == "JUL" || m == "JUL." || m == "7" || m == "07") return 7;
            if (m == "AGO" || m == "AGO." || m == "8" || m == "08") return 8;
            if (m == "SET" || m == "SET." || m == "9" || m == "09") return 9;
            if (m == "OUT" || m == "OUT." || m == "10") return 10;
            if (m == "NOV" || m == "NOV." || m == "11") return 11;
            if (m == "DEZ" || m == "DEZ." || m == "12") return 12;

            if (int.TryParse(m, out var n) && n >= 1 && n <= 12) return n;
            return 99;
        }

        private static bool ContainsAny(string text, params string[] tokens)
        {
            var t = (text ?? "").Trim().ToLowerInvariant();
            if (t.Length == 0) return false;
            foreach (var tok in tokens)
            {
                var s = (tok ?? "").Trim().ToLowerInvariant();
                if (s.Length == 0) continue;
                if (t.Contains(s)) return true;
            }
            return false;
        }

        private async Task<DateTime?> TryGetLatestIaSnapshotAsync(CancellationToken ct)
        {
            return await _context.IaEtlRun.AsNoTracking()
                .Where(r => r.Status == "Success")
                .OrderByDescending(r => r.DataRef)
                .Select(r => (DateTime?)r.DataRef)
                .FirstOrDefaultAsync(ct);
        }

        private async Task<(bool handled, string reply, string intent, string templateKey)> TryHandleMetasVendasAsync(int userId, string msg, CancellationToken ct)
        {
            if (!ContainsAny(msg,
                    "meta", "metas",
                    "venda", "vendas",
                    "faturamento",
                    "ano passado", "ano anterior",
                    "ano atual",
                    "comparar", "comparativo",
                    "atingimento", "realizado",
                    "crescimento", "queda",
                    "yoy", "yo y", "yo-y"))
            {
                return (false, "", "", "");
            }

            Usuario? usuario = null;
            try
            {
                usuario = await _context.Usuario.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
            }
            catch
            {
            }

            var isAdmin = (usuario?.GrupoId).GetValueOrDefault() == 1;
            if (!isAdmin)
            {
                return (true, "Esse resumo de metas/vendas está disponível apenas na visão do admin.", "METAS_VENDAS", "not_admin");
            }

            var cardAgg = await _context.CardDashVendedor.AsNoTracking()
                .GroupBy(_ => 1)
                .Select(g => new
                {
                    MetaMes = g.Sum(x => (decimal?)x.MetaMes) ?? 0m,
                    VendaMes = g.Sum(x => (decimal?)x.VendaMes) ?? 0m,
                    TotalAno = g.Sum(x => (decimal?)x.VaorTotalAno) ?? 0m,
                    QuantFaturar = g.Sum(x => (decimal?)x.QuantFaturar) ?? 0m,
                    ValorFaturar = g.Sum(x => (decimal?)x.ValorFaturar) ?? 0m,
                    QuantPedidoOrcamento = g.Sum(x => (decimal?)x.QuantPedidoOrcamento) ?? 0m,
                    ValorPedidoOrcamento = g.Sum(x => (decimal?)x.ValorPedidoOrcamento) ?? 0m,
                    QuantPedido = g.Sum(x => (decimal?)x.QuantPedido) ?? 0m,
                    ValorPedido = g.Sum(x => (decimal?)x.ValorPedido) ?? 0m,
                    ClienteSemVenda = g.Sum(x => (decimal?)x.ClienteSemVenda) ?? 0m
                })
                .FirstOrDefaultAsync(ct);

            if (cardAgg == null)
            {
                return (true, "Ainda não tenho dados do Dashboard salvos no banco (tabelas Grafico/VendaxMeta/CardDashVendedor). Atualize o Dashboard e tente novamente.", "METAS_VENDAS", "sem_dados_dashboard");
            }

            var metaMes = cardAgg.MetaMes;
            var vendasMes = cardAgg.VendaMes;

            var ating = metaMes > 0 ? (vendasMes / metaMes) : 0m;
            var atingTxt = metaMes > 0 ? string.Format(new CultureInfo("pt-BR"), "{0:P0}", ating) : "N/A";

            var detalhesMensais = ContainsAny(msg, "mês a mês", "mes a mes", "mensal", "por mês", "por mes", "detalhe", "detalhes", "gráfico", "grafico");
            var comparativoAno = ContainsAny(msg, "ano passado", "ano anterior", "comparar", "comparativo", "yoy", "yo y", "yo-y");

            var sb = new StringBuilder();
            sb.AppendLine("Resumo de Metas e Vendas (Admin)");
            sb.AppendLine($"- Meta do mês: {FormatMoney(metaMes)}");
            sb.AppendLine($"- Vendas do mês: {FormatMoney(vendasMes)} (atingimento: {atingTxt})");
            sb.AppendLine($"- Total ano: {FormatMoney(cardAgg.TotalAno)}");
            sb.AppendLine($"- Pedidos a faturar: {cardAgg.QuantFaturar:0} ({FormatMoney(cardAgg.ValorFaturar)})");
            sb.AppendLine($"- Orçamentos: {cardAgg.QuantPedidoOrcamento:0} ({FormatMoney(cardAgg.ValorPedidoOrcamento)})");
            sb.AppendLine($"- Pedidos: {cardAgg.QuantPedido:0} ({FormatMoney(cardAgg.ValorPedido)})");
            sb.AppendLine($"- Clientes sem venda: {cardAgg.ClienteSemVenda:0}");

            if (detalhesMensais)
            {
                sb.AppendLine();
                var vendaxMeta = await _context.VendaxMeta.AsNoTracking()
                    .GroupBy(v => v.Month)
                    .Select(g => new
                    {
                        Month = g.Key,
                        Meta = g.Sum(x => (decimal?)x.Meta) ?? 0m,
                        Actual = g.Sum(x => (decimal?)x.Actual) ?? 0m
                    })
                    .ToListAsync(ct);

                if (vendaxMeta.Count > 0)
                {
                    sb.AppendLine("Meta x Vendas (mês a mês):");
                    foreach (var it in vendaxMeta.OrderBy(x => GetMonthOrder(x.Month)))
                    {
                        var mes = (it.Month ?? "").Trim();
                        if (string.IsNullOrWhiteSpace(mes)) mes = "-";
                        sb.AppendLine($"- {mes}: Meta {FormatMoney(it.Meta)} | Vendas {FormatMoney(it.Actual)}");
                    }
                }

                if (comparativoAno)
                {
                    var grafico = await _context.Grafico.AsNoTracking()
                        .GroupBy(g => g.Mes)
                        .Select(g => new
                        {
                            Mes = g.Key,
                            AnoAtual = g.Sum(x => (decimal?)x.AnoAtual) ?? 0m,
                            AnoAnterior = g.Sum(x => (decimal?)x.AnoAnterior) ?? 0m
                        })
                        .ToListAsync(ct);

                    if (grafico.Count > 0)
                    {
                        sb.AppendLine();
                        sb.AppendLine("Comparativo ano atual x ano anterior (mês a mês):");
                        foreach (var g in grafico.OrderBy(x => GetMonthOrder(x.Mes)))
                        {
                            var mes = (g.Mes ?? "").Trim();
                            if (string.IsNullOrWhiteSpace(mes)) mes = "-";
                            sb.AppendLine($"- {mes}: {FormatMoney(g.AnoAtual)} | {FormatMoney(g.AnoAnterior)}");
                        }
                    }
                }
            }
            else
            {
                sb.AppendLine();
                sb.Append("Se quiser o detalhamento mês a mês, peça: \"mês a mês\" ou \"comparativo mês a mês\".");
            }

            return (true, sb.ToString().Trim(), "METAS_VENDAS", detalhesMensais ? "admin_mensal" : "admin_resumo");
        }

        [HttpGet("health")]
        public IActionResult Health()
        {
            return Ok(new { ok = true });
        }

        [HttpGet("chat/history")]
        public async Task<IActionResult> History([FromQuery] int? userId)
        {
            var uid = userId.GetValueOrDefault(1);
            var today = DateTime.UtcNow.Date;

            var session = await _context.IaChatSession
                .AsNoTracking()
                .Where(s => s.UserId == uid && s.DataRef == today)
                .OrderByDescending(s => s.LastMessageAt)
                .FirstOrDefaultAsync();

            if (session == null)
            {
                return Ok(new { sessionId = (long?)null, messages = Array.Empty<object>() });
            }

            var msgs = await _context.IaChatMessage
                .AsNoTracking()
                .Where(m => m.SessionId == session.Id)
                .OrderBy(m => m.CreatedAt)
                .Select(m => new { m.Id, m.Role, m.Content, m.CreatedAt })
                .ToListAsync();

            return Ok(new { sessionId = session.Id, messages = msgs });
        }

        [HttpPost("chat/reset")]
        public async Task<IActionResult> Reset([FromBody] IAChatRequest req)
        {
            var uid = (req?.UserId).GetValueOrDefault(1);
            var today = DateTime.UtcNow.Date;

            var sessions = await _context.IaChatSession
                .Where(s => s.UserId == uid && s.DataRef == today)
                .ToListAsync();

            if (sessions.Count == 0)
            {
                return Ok(new { ok = true });
            }

            var sessionIds = sessions.Select(s => s.Id).ToList();
            var messages = await _context.IaChatMessage
                .Where(m => sessionIds.Contains(m.SessionId))
                .ToListAsync();

            _context.IaChatMessage.RemoveRange(messages);
            _context.IaChatSession.RemoveRange(sessions);
            await _context.SaveChangesAsync();

            return Ok(new { ok = true });
        }

        [HttpGet("suggestions")]
        public async Task<IActionResult> Suggestions([FromQuery] int? userId, [FromQuery] int top = 5)
        {
            var uid = userId.GetValueOrDefault(1);
            var today = DateTime.UtcNow.Date;
            if (top <= 0) top = 5;
            if (top > 20) top = 20;

            var itens = await _context.IaChatQueryStatsDia
                .AsNoTracking()
                .Where(s => s.UserId == uid && s.DataRef == today)
                .OrderByDescending(s => s.Count)
                .ThenByDescending(s => s.UpdatedAt)
                .Take(top)
                .Select(s => new { s.Intent, s.TemplateKey, s.Count })
                .ToListAsync();

            return Ok(new { dataRef = today, suggestions = itens });
        }

        [HttpPost("chat")]
        public async Task<IActionResult> Chat([FromBody] IAChatRequest req, CancellationToken ct)
        {
            var msg = (req?.Message ?? "").Trim();
            if (string.IsNullOrWhiteSpace(msg))
            {
                return BadRequest(new { message = "Mensagem vazia" });
            }

            var uid = (req?.UserId).GetValueOrDefault(1);
            var now = DateTime.UtcNow;
            var today = now.Date;

            IaChatSession? session = null;
            long? sessionId = null;
            var history = new List<LlmMessage>();

            try
            {
                session = await _context.IaChatSession
                    .Where(s => s.UserId == uid && s.DataRef == today)
                    .OrderByDescending(s => s.LastMessageAt)
                    .FirstOrDefaultAsync();

                if (session == null)
                {
                    session = new IaChatSession
                    {
                        UserId = uid,
                        DataRef = today,
                        CreatedAt = now,
                        LastMessageAt = now,
                        Title = null
                    };
                    _context.IaChatSession.Add(session);
                    await _context.SaveChangesAsync();
                }

                session.LastMessageAt = now;
                sessionId = session.Id;

                var lastMsgs = await _context.IaChatMessage
                    .AsNoTracking()
                    .Where(m => m.SessionId == session.Id)
                    .OrderByDescending(m => m.CreatedAt)
                    .Take(16)
                    .ToListAsync();

                lastMsgs.Reverse();
                foreach (var m in lastMsgs)
                {
                    var role = (m.Role ?? "").Trim().ToLowerInvariant();
                    if (role != "user" && role != "assistant") continue;
                    history.Add(new LlmMessage
                    {
                        Role = role,
                        Content = m.Content ?? ""
                    });
                }

                var userMsg = new IaChatMessage
                {
                    SessionId = session.Id,
                    UserId = uid,
                    DataRef = today,
                    Role = "user",
                    Content = msg,
                    CreatedAt = now
                };
                _context.IaChatMessage.Add(userMsg);
                await _context.SaveChangesAsync();
            }
            catch
            {
                session = null;
                sessionId = null;
                history = new List<LlmMessage>();
            }

            var (handled, toolReply, toolIntent, toolTemplateKey) = await TryHandleMetasVendasAsync(uid, msg, ct);
            var reply = handled ? toolReply : await GenerateReplyAsync(history, msg, ct);
            var intent = handled ? toolIntent : "CHAT";
            var templateKey = handled ? toolTemplateKey : "free_text";

            try
            {
                if (session != null)
                {
                    var botMsg = new IaChatMessage
                    {
                        SessionId = session.Id,
                        UserId = uid,
                        DataRef = today,
                        Role = "assistant",
                        Content = reply,
                        CreatedAt = DateTime.UtcNow
                    };
                    _context.IaChatMessage.Add(botMsg);

                    var stat = await _context.IaChatQueryStatsDia
                        .Where(s => s.UserId == uid && s.DataRef == today && s.Intent == intent && s.TemplateKey == templateKey)
                        .FirstOrDefaultAsync();

                    if (stat == null)
                    {
                        stat = new IaChatQueryStatsDia
                        {
                            UserId = uid,
                            DataRef = today,
                            Intent = intent,
                            TemplateKey = templateKey,
                            Count = 1,
                            UpdatedAt = now
                        };
                        _context.IaChatQueryStatsDia.Add(stat);
                    }
                    else
                    {
                        stat.Count += 1;
                        stat.UpdatedAt = now;
                    }

                    await _context.SaveChangesAsync();
                }
            }
            catch
            {
            }

            return Ok(new IAChatResponse { Reply = reply, SessionId = sessionId });
        }
    }
}
