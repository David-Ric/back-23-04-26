using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Serialization;
using Dapper;
using MySqlConnector;
using PortalGrupoAlyne.Model.Dtos.Sankhya;

namespace PortalGrupoAlyne.Services
{
    public class SankhyaService //: ISankhyaService
    {

        //const string EndPoint = "http://10.0.0.254:8280/";
        //const string EndPoint = "http://10.0.0.253:8180/";
        static HttpClient client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        public enum SankhyaAuthScope
        {
            Default = 0,
            RD = 1
        }

        static string jsessionid = null;
        static string jsessionidRD = null;

        static string? sankhyaAccessToken = null;
        static string sankhyaTokenType = "Bearer";
        static long sankhyaTokenExpiresAtMs = 0;

        static string? sankhyaAccessTokenRD = null;
        static string sankhyaTokenTypeRD = "Bearer";
        static long sankhyaTokenExpiresAtMsRD = 0;

        static readonly SemaphoreSlim sankhyaSessionLockDefault = new SemaphoreSlim(1, 1);
        static readonly SemaphoreSlim sankhyaSessionLockRD = new SemaphoreSlim(1, 1);
        //public SankhyaService() { }

        public static async Task<T> ExecuteWithLoginLogout<T>(IConfiguration configuration, Func<Task<T>> action)
        {
            return await ExecuteWithLoginLogout(configuration, SankhyaAuthScope.Default, action);
        }

        public static async Task<T> ExecuteWithLoginLogout<T>(IConfiguration configuration, SankhyaAuthScope scope, Func<Task<T>> action)
        {
            var l = scope == SankhyaAuthScope.RD ? sankhyaSessionLockRD : sankhyaSessionLockDefault;
            var acquired = await l.WaitAsync(TimeSpan.FromSeconds(30));
            if (!acquired) throw new TimeoutException("Sessão Sankhya ocupada. Tente novamente em instantes.");
            try
            {
                var configuracao = obterConfiguracoes(configuration);
                var modelo = NormalizarLoginModelo(configuracao?.SankhyaLoginModelo);
                var ok = await EnsureAuthenticated(configuration, configuracao, modelo, scope);
                if (!ok) throw new UnauthorizedAccessException("Falha ao autenticar no Sankhya.");

                return await action();
            }
            finally
            {
                l.Release();
            }
        }

        public static Task ExecuteWithLoginLogout(IConfiguration configuration, Func<Task> action)
        {
            return ExecuteWithLoginLogout<object?>(configuration, async () =>
            {
                await action();
                return null;
            });
        }

        public static Task ExecuteWithLoginLogout(IConfiguration configuration, SankhyaAuthScope scope, Func<Task> action)
        {
            return ExecuteWithLoginLogout<object?>(configuration, scope, async () =>
            {
                await action();
                return null;
            });
        }

        private static string NormalizarLoginModelo(string? modelo)
        {
            var v = (modelo ?? "").Trim().ToLowerInvariant();
            return v == "v2" ? "v2" : "v1";
        }

        private static long AgoraMs()
        {
            return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }

        private static string EnsureTrailingSlash(string? url)
        {
            var v = (url ?? "").Trim();
            if (v.Length == 0) return "";
            return v.EndsWith("/") ? v : v + "/";
        }

        private static string ObterBaseUrl(Configuracao configuracao, string modelo)
        {
            if (modelo == "v2")
            {
                var v = configuracao?.SankhyaGatewayServidor;
                if (string.IsNullOrWhiteSpace(v)) v = configuracao?.SankhyaServidor;
                if (string.IsNullOrWhiteSpace(v)) v = "https://api.sankhya.com.br/gateway/v1/";
                return EnsureTrailingSlash(v);
            }

            return EnsureTrailingSlash(configuracao?.SankhyaServidor);
        }

        private static void ApplyAuthHeaders(HttpRequestMessage request, Configuracao configuracao, string modelo, SankhyaAuthScope scope)
        {
            if (modelo == "v2")
            {
                var tokenType = scope == SankhyaAuthScope.RD ? sankhyaTokenTypeRD : sankhyaTokenType;
                var accessToken = scope == SankhyaAuthScope.RD ? sankhyaAccessTokenRD : sankhyaAccessToken;
                request.Headers.Authorization = new AuthenticationHeaderValue(tokenType, accessToken);
                if (!string.IsNullOrWhiteSpace(configuracao.SankhyaToken))
                {
                    request.Headers.TryAddWithoutValidation("X-Token", configuracao.SankhyaToken);
                }
                return;
            }

            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", scope == SankhyaAuthScope.RD ? jsessionidRD : jsessionid);
        }

        private sealed class SankhyaAuthResponse
        {
            [JsonPropertyName("access_token")]
            public string? AccessToken { get; set; }

            [JsonPropertyName("token_type")]
            public string? TokenType { get; set; }

            [JsonPropertyName("expires_in")]
            public long? ExpiresIn { get; set; }
        }

        private static string UrlEncode(string value)
        {
            return Uri.EscapeDataString(value ?? "");
        }

        private static bool HasValidAccessToken(SankhyaAuthScope scope)
        {
            var now = AgoraMs();
            var token = scope == SankhyaAuthScope.RD ? sankhyaAccessTokenRD : sankhyaAccessToken;
            var expiresAtMs = scope == SankhyaAuthScope.RD ? sankhyaTokenExpiresAtMsRD : sankhyaTokenExpiresAtMs;
            return !string.IsNullOrWhiteSpace(token) && now < (expiresAtMs - 60000);
        }

        private static async Task<bool> EnsureAuthenticated(IConfiguration configuration, Configuracao configuracao, string modelo, SankhyaAuthScope scope)
        {
            if (modelo == "v2")
            {
                if (HasValidAccessToken(scope))
                {
                    return true;
                }

                return await EnsureAccessToken(configuracao, scope);
            }

            var sid = scope == SankhyaAuthScope.RD ? jsessionidRD : jsessionid;
            if (!string.IsNullOrWhiteSpace(sid))
            {
                return true;
            }

            var loginResult = await login(configuration, configuracao, scope) as LoginResponse;
            return loginResult != null && loginResult.status == "1";
        }

        private static string ObterClientIdV2(Configuracao configuracao, SankhyaAuthScope scope)
        {
            var v = scope == SankhyaAuthScope.RD ? (configuracao.SankhyaClientIdRD ?? "") : (configuracao.SankhyaClientId ?? "");
            v = v.Trim();
            if (v.Length > 0) return v;
            return (configuracao.SankhyaClientId ?? "").Trim();
        }

        private static async Task<bool> EnsureAccessToken(Configuracao configuracao, SankhyaAuthScope scope)
        {
            var now = AgoraMs();
            var token = scope == SankhyaAuthScope.RD ? sankhyaAccessTokenRD : sankhyaAccessToken;
            var expiresAtMs = scope == SankhyaAuthScope.RD ? sankhyaTokenExpiresAtMsRD : sankhyaTokenExpiresAtMs;
            if (!string.IsNullOrWhiteSpace(token) && now < (expiresAtMs - 60000))
            {
                return true;
            }

            var urlToken = (configuracao.SankhyaUrlToken ?? "").Trim();
            if (string.IsNullOrWhiteSpace(urlToken))
            {
                urlToken = "https://api.sankhya.com.br/authenticate";
            }

            var xToken = (configuracao.SankhyaToken ?? "").Trim();
            var clientId = ObterClientIdV2(configuracao, scope);
            var clientSecret = (configuracao.SankhyaSecret ?? "").Trim();
            if (xToken.Length == 0 || clientId.Length == 0 || clientSecret.Length == 0)
            {
                if (scope == SankhyaAuthScope.RD)
                {
                    sankhyaAccessTokenRD = null;
                    sankhyaTokenTypeRD = "Bearer";
                    sankhyaTokenExpiresAtMsRD = 0;
                }
                else
                {
                    sankhyaAccessToken = null;
                    sankhyaTokenType = "Bearer";
                    sankhyaTokenExpiresAtMs = 0;
                }
                return false;
            }

            var body =
                "client_id=" + UrlEncode(clientId) +
                "&client_secret=" + UrlEncode(clientSecret) +
                "&grant_type=client_credentials";

            using var request = new HttpRequestMessage(HttpMethod.Post, urlToken);
            request.Content = new StringContent(body, Encoding.UTF8, "application/x-www-form-urlencoded");
            request.Headers.TryAddWithoutValidation("X-Token", xToken);

            using var response = await client.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                if (scope == SankhyaAuthScope.RD)
                {
                    sankhyaAccessTokenRD = null;
                    sankhyaTokenTypeRD = "Bearer";
                    sankhyaTokenExpiresAtMsRD = 0;
                }
                else
                {
                    sankhyaAccessToken = null;
                    sankhyaTokenType = "Bearer";
                    sankhyaTokenExpiresAtMs = 0;
                }
                return false;
            }

            var raw = await response.Content.ReadAsStringAsync();
            var parsed = JsonSerializer.Deserialize<SankhyaAuthResponse>(raw);
            var accessToken = (parsed?.AccessToken ?? "").Trim();
            if (accessToken.Length == 0)
            {
                if (scope == SankhyaAuthScope.RD)
                {
                    sankhyaAccessTokenRD = null;
                    sankhyaTokenTypeRD = "Bearer";
                    sankhyaTokenExpiresAtMsRD = 0;
                }
                else
                {
                    sankhyaAccessToken = null;
                    sankhyaTokenType = "Bearer";
                    sankhyaTokenExpiresAtMs = 0;
                }
                return false;
            }

            var tokenType = (parsed?.TokenType ?? "Bearer").Trim();
            var expiresIn = parsed?.ExpiresIn ?? 900;

            if (scope == SankhyaAuthScope.RD)
            {
                sankhyaAccessTokenRD = accessToken;
                sankhyaTokenTypeRD = tokenType.Length == 0 ? "Bearer" : tokenType;
                sankhyaTokenExpiresAtMsRD = AgoraMs() + (expiresIn * 1000);
            }
            else
            {
                sankhyaAccessToken = accessToken;
                sankhyaTokenType = tokenType.Length == 0 ? "Bearer" : tokenType;
                sankhyaTokenExpiresAtMs = AgoraMs() + (expiresIn * 1000);
            }
            return true;
        }

        private static (string usuario, string senha) ObterCredenciaisV1(Configuracao configuracao, SankhyaAuthScope scope)
        {
            if (scope == SankhyaAuthScope.RD)
            {
                var u = (configuracao.SankhyaUsuarioRD ?? "").Trim();
                var p = (configuracao.SankhyaSenhaRD ?? "").Trim();
                if (u.Length > 0 && p.Length > 0) return (u, p);
            }
            return ((configuracao.SankhyaUsuario ?? "").Trim(), (configuracao.SankhyaSenha ?? "").Trim());
        }

        public static Task<Object> login(IConfiguration configuration)
        {
            var configuracao = obterConfiguracoes(configuration);
            return login(configuration, configuracao, SankhyaAuthScope.Default);
        }

        private static async Task<Object> login(IConfiguration configuration, Configuracao configuracao, SankhyaAuthScope scope)
        {
            var cred = ObterCredenciaisV1(configuracao, scope);
            string url = $"{EnsureTrailingSlash(configuracao.SankhyaServidor)}mge/service.sbr?serviceName=MobileLoginSP.login&outputType=json";
            string body = @"{""serviceName"": ""MobileLoginSP.login"", 
                                ""requestBody"":{
                                    ""NOMUSU"":{""$"":""$SankhyaUsuario""},
                                    ""INTERNO"":{""$"":""$SankhyaSenha""},
                                    ""KEEPCONNECTED"":{""$"":""S""} 
                                }
                            }";
            body = body.Replace("$SankhyaUsuario", cred.usuario);
            body = body.Replace("$SankhyaSenha", cred.senha);
            //Console.WriteLine("url" + url);
            //Console.WriteLine("body" + body);

            HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");

            HttpResponseMessage response = await client.SendAsync(request);
            response.EnsureSuccessStatusCode();
            LoginResponse? result = await response.Content.ReadFromJsonAsync<LoginResponse>();
            if (result != null && result.status == "1")
            {
                var sid = result.responseBody.jsessionid.ATRIBUTO;
                if (scope == SankhyaAuthScope.RD) jsessionidRD = sid;
                else jsessionid = sid;
            }

            return result;
        }

        public static Task<Object> logout(IConfiguration configuration)
        {
            return logout(configuration, SankhyaAuthScope.Default);
        }

        public static async Task<Object> logout(IConfiguration configuration, SankhyaAuthScope scope)
        {
            Configuracao configuracao = obterConfiguracoes(configuration);
            if (NormalizarLoginModelo(configuracao?.SankhyaLoginModelo) == "v2")
            {
                return new { status = "1" };
            }

            string url = $"{EnsureTrailingSlash(configuracao.SankhyaServidor)}mge/service.sbr?serviceName=MobileLoginSP.logout&outputType=json";
            string body = @"{""serviceName"" : ""MobileLoginSP.logout"", 
                ""status"":""1"",
                ""pendingPrinting"":""false"",
            }";

            HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", scope == SankhyaAuthScope.RD ? jsessionidRD : jsessionid);

            HttpResponseMessage response = await client.SendAsync(request);
            response.EnsureSuccessStatusCode();
            LogoutResponse? result = await response.Content.ReadFromJsonAsync<LogoutResponse>();

            return result;
        }

        public static Task<QueryResponse> executeQuery(IConfiguration configuration, string sql)
        {
            return executeQuery(configuration, sql, SankhyaAuthScope.Default);
        }

        public static async Task<QueryResponse> executeQuery(IConfiguration configuration, string sql, SankhyaAuthScope scope)
        {
            Configuracao configuracao = obterConfiguracoes(configuration);
            var modelo = NormalizarLoginModelo(configuracao?.SankhyaLoginModelo);
            var baseUrl = ObterBaseUrl(configuracao, modelo);
            string url = $"{baseUrl}mge/service.sbr?serviceName=DbExplorerSP.executeQuery&outputType=json";
            string body = @"{""serviceName"" : ""DbExplorerSP.executeQuery"", 
                                ""requestBody"": {
                                    ""sql"": ""query""
                                }
                            }";
            body = body.Replace("query", sql);
            //Console.WriteLine(body);

            HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            ApplyAuthHeaders(request, configuracao, modelo, scope);

            HttpResponseMessage response = await client.SendAsync(request);
            response.EnsureSuccessStatusCode();
            QueryResponse? result = await response.Content.ReadFromJsonAsync<QueryResponse>();

            return result;
        }

        public static string getJsessionid()
        {
            return jsessionid;
        }

        public static Configuracao obterConfiguracoes(IConfiguration configuration)
        {
            string MySqlCon = configuration.GetConnectionString("DefaultConnection");
            using var con = new MySqlConnection(MySqlCon);
            con.Open();
            Configuracao configuracao = con.QueryFirst<Configuracao>("SELECT * FROM Configuracao WHERE id=@id", new { id = 1 });
            con.Close();
            return configuracao;
        }

        public static async Task<Object> EnviarPedido(IConfiguration configuration, PedidoVendaRequest pedido)
        {
            var result = "Erro ao utilizar a API Sankhya";
            Configuracao configuracao = obterConfiguracoes(configuration);
            StringBuilder sb = new StringBuilder();
            var modelo = NormalizarLoginModelo(configuracao?.SankhyaLoginModelo);
            var baseUrl = ObterBaseUrl(configuracao, modelo);
            string url =
                modelo == "v2"
                    ? $"{baseUrl}mge/service.sbr?serviceName=CRUDServiceProvider.saveRecord&Application=DynaformLauncher&resourceID=br.com.sankhya.menu.adicional.AD_Z38"
                    : $"{baseUrl}mge/service.sbr?serviceName=CRUDServiceProvider.saveRecord&Application=DynaformLauncher&mgeSession={jsessionid}&resourceID=br.com.sankhya.menu.adicional.AD_Z38";
            string body = "";
            string sValor;

            sValor = pedido.CabecalhoPedidoVenda.Valor.ToString();
            sValor = sValor.Replace(",", ".");

            sb.AppendLine(@"<serviceRequest serviceName=""CRUDServiceProvider.saveRecord"">");
            sb.AppendLine(" <requestBody>");
            sb.AppendLine(@"    <dataSet rootEntity=""AD_Z38"" includePresentationFields=""S"" datasetid=""1659004301295_1"">");
            sb.AppendLine(@"        <entity path=""""><fieldset list=""*""/></entity>");
            sb.AppendLine(@"        <entity path=""Parceiro""><field name=""NOMEPARC""/></entity>");
            sb.AppendLine("         <dataRow>");
            sb.AppendLine("             <localFields>");
            sb.AppendLine($"                 <PALMPV><![CDATA[{pedido.CabecalhoPedidoVenda.PalmPV}]]></PALMPV>");
            sb.AppendLine($"                 <EMP>{pedido.CabecalhoPedidoVenda.Filial}</EMP>");
            sb.AppendLine($"                 <TIPPED>{pedido.CabecalhoPedidoVenda.TipPed}</TIPPED>");
            sb.AppendLine($"                 <VEND>{pedido.CabecalhoPedidoVenda.VendedorId.ToString()}</VEND>");
            sb.AppendLine($"                 <CLIENT>{pedido.CabecalhoPedidoVenda.ParceiroId.ToString()}</CLIENT>");
            sb.AppendLine($"                 <COND>{pedido.CabecalhoPedidoVenda.TipoNegociacaoId.ToString()}</COND>");
            sb.AppendLine($"                <DATA>{pedido.CabecalhoPedidoVenda.Data.ToString("dd/MM/yyyy")}</DATA>");
            sb.AppendLine($"                 <VALOR>{sValor}</VALOR>");
            sb.AppendLine($"                 <DTENTR>{pedido.CabecalhoPedidoVenda.DataEntrega.ToString("dd/MM/yyyy")}</DTENTR>");
            sb.AppendLine($"                 <OBS><![CDATA[{pedido.CabecalhoPedidoVenda.Observacao}]]></OBS>");
            sb.AppendLine("             </localFields>");
            sb.AppendLine("         </dataRow>");
            sb.AppendLine("     </dataSet>");
            sb.AppendLine("     <clientEventList/>");
            sb.AppendLine(" </requestBody>");
            sb.AppendLine("</serviceRequest>");

            body = sb.ToString();

            // Console.WriteLine(body);

            HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/xml"));
            request.Content = new StringContent(body, Encoding.UTF8, "text/xml");
            ApplyAuthHeaders(request, configuracao, modelo, SankhyaAuthScope.Default);


            HttpResponseMessage response = await client.SendAsync(request);
            response.EnsureSuccessStatusCode();

            string responseBody = await response.Content.ReadAsStringAsync();

            var xmlSerializer = new XmlSerializer(typeof(PedidoVendaResponse));
            StringReader textReader = new StringReader(responseBody);
            var result2 = xmlSerializer.Deserialize(textReader);

            string status = responseBody.Substring(responseBody.IndexOf("status"), 9);
            status = status.Substring(8, 1);

            // *************************
            // Se obtiver sucesso ao enviar ao cabe�alho, envia tamb�m os itens
            // *************************
            if (status == "1")
            {
                //StringBuilder sb = new StringBuilder();
                //result = "Erro ao utilizar a API Sankhya";
               // result = responseBody;
                url =
                    modelo == "v2"
                        ? $"{baseUrl}mge/service.sbr?serviceName=CRUDServiceProvider.saveRecord&Application=DynaformLauncher&resourceID=br.com.sankhya.menu.adicional.AD_Z39"
                        : $"{baseUrl}mge/service.sbr?serviceName=CRUDServiceProvider.saveRecord&Application=DynaformLauncher&mgeSession={jsessionid}&resourceID=br.com.sankhya.menu.adicional.AD_Z39";
                sb.Clear();
                sb.AppendLine(@"<serviceRequest serviceName=""CRUDServiceProvider.saveRecord"">");
                sb.AppendLine(" <requestBody>");
                sb.AppendLine(@"    <dataSet rootEntity=""AD_Z39"" includePresentationFields=""S"" datasetid=""1667584438688_4"">");
                sb.AppendLine(@"        <entity path=""""><fieldset list=""*""/></entity>");
                sb.AppendLine(@"        <entity path=""Produto""><field name=""DESCRPROD""/></entity>");

                IList<Model.Dtos.Sankhya.ItemPedidoVenda> itens = pedido.ItemPedidoVenda;

                decimal total = 0;
                string sQuant, sValUnit;
                foreach (var item in itens)
                {
                    sQuant = item.Quant.ToString();
                    sQuant = sQuant.Replace(",", ".");
                    sValUnit = item.ValUnit.ToString();
                    sValUnit = sValUnit.Replace(",", ".");

                    sb.AppendLine("         <dataRow>");
                    sb.AppendLine("             <localFields>");
                    sb.AppendLine($"                <VEND>{item.VendedorId}</VEND>");
                    sb.AppendLine($"                <CODPRO>{item.ProdutoId}</CODPRO>");
                    sb.AppendLine($"                <QTDE>{sQuant}</QTDE>");
                    sb.AppendLine($"                <PUNIT>{sValUnit}</PUNIT>");
                    sb.AppendLine("             </localFields>");
                    sb.AppendLine("             <foreingKey>");
                    sb.AppendLine($"                <PALMPV><![CDATA[{pedido.CabecalhoPedidoVenda.PalmPV}]]></PALMPV>");
                    sb.AppendLine("             </foreingKey>");
                    sb.AppendLine("         </dataRow>");

                    total += item.Quant * item.ValUnit;
                }

                sb.AppendLine("     </dataSet>");
                sb.AppendLine("     <clientEventList/>");
                sb.AppendLine("  </requestBody>");
                sb.AppendLine("</serviceRequest>");

                body = sb.ToString();
                Console.WriteLine(body);

                request = new HttpRequestMessage(HttpMethod.Post, url);
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/xml"));
                request.Content = new StringContent(body, Encoding.UTF8, "text/xml");
                ApplyAuthHeaders(request, configuracao, modelo, SankhyaAuthScope.Default);

                response = await client.SendAsync(request);
                response.EnsureSuccessStatusCode();

                responseBody = await response.Content.ReadAsStringAsync();

                xmlSerializer = new XmlSerializer(typeof(PedidoVendaResponse));
                textReader = new StringReader(responseBody);
                result2 = xmlSerializer.Deserialize(textReader);

                status = responseBody.Substring(responseBody.IndexOf("status"), 9);
                status = status.Substring(8, 1);
                if (status == "1")
                {
                    result = "Sucesso";
                }
                else
                {

                    PedidoVendaResponse? pedRes = result2 as PedidoVendaResponse;
                    string txtenc = pedRes.statusMessage.ToString();

                    byte[] data = Convert.FromBase64String(txtenc);
                    // string decotxt = Encoding.UTF8.GetString(data);
                    string decotxt = Encoding.GetEncoding("ISO-8859-1").GetString(data);
                    result = decotxt;

                }
            }
            else
            {
                PedidoVendaResponse? pedRes = result2 as PedidoVendaResponse;

                string txtenc = pedRes.statusMessage.ToString();

                byte[] data = Convert.FromBase64String(txtenc);
                // string decotxt = Encoding.UTF8.GetString(data);
                string decotxt = Encoding.GetEncoding("ISO-8859-1").GetString(data);

                result = decotxt;
            }


            return result;
        }

        public static async Task<Object> EnviarPedidoItensPrimeiro(IConfiguration configuration, PedidoVendaRequest pedido)
        {
            var result = "Erro ao utilizar a API Sankhya";
            Configuracao configuracao = obterConfiguracoes(configuration);
            StringBuilder sb = new StringBuilder();
            var modelo = NormalizarLoginModelo(configuracao?.SankhyaLoginModelo);
            var baseUrl = ObterBaseUrl(configuracao, modelo);
            string url =
                modelo == "v2"
                    ? $"{baseUrl}mge/service.sbr?serviceName=CRUDServiceProvider.saveRecord&Application=DynaformLauncher&resourceID=br.com.sankhya.menu.adicional.AD_Z39"
                    : $"{baseUrl}mge/service.sbr?serviceName=CRUDServiceProvider.saveRecord&Application=DynaformLauncher&mgeSession={jsessionid}&resourceID=br.com.sankhya.menu.adicional.AD_Z39";
            string body;
            string responseBody = "";
            string status = "";

            IList<Model.Dtos.Sankhya.ItemPedidoVenda> itens = pedido?.ItemPedidoVenda ?? new List<Model.Dtos.Sankhya.ItemPedidoVenda>();
            string palmPv = pedido?.CabecalhoPedidoVenda?.PalmPV ?? "";
            int expectedCount = itens.Count;

            string lastItemError = "";
            bool itensOk = false;
            const int batchSize = 50;
            for (int tentativa = 0; tentativa < 3; tentativa++)
            {
                int existentes = await ObterQuantidadeItensAdZ39(configuration, palmPv);
                if (existentes > 0)
                {
                    await ApagarItensAdZ39(configuration, palmPv);
                }

                bool loteOk = true;
                for (int start = 0; start < itens.Count; start += batchSize)
                {
                    sb.Clear();
                    sb.AppendLine(@"<serviceRequest serviceName=""CRUDServiceProvider.saveRecord"">");
                    sb.AppendLine(" <requestBody>");
                    sb.AppendLine(@"    <dataSet rootEntity=""AD_Z39"" includePresentationFields=""S"" datasetid=""1667584438688_4"">");
                    sb.AppendLine(@"        <entity path=""""><fieldset list=""*""/></entity>");
                    sb.AppendLine(@"        <entity path=""Produto""><field name=""DESCRPROD""/></entity>");

                    int end = Math.Min(start + batchSize, itens.Count);
                    for (int i = start; i < end; i++)
                    {
                        var item = itens[i];
                        string sQuant = item.Quant.ToString().Replace(",", ".");
                        string sValUnit = item.ValUnit.ToString().Replace(",", ".");

                        sb.AppendLine("         <dataRow>");
                        sb.AppendLine("             <localFields>");
                        sb.AppendLine($"                <VEND>{item.VendedorId}</VEND>");
                        sb.AppendLine($"                <CODPRO>{item.ProdutoId}</CODPRO>");
                        sb.AppendLine($"                <QTDE>{sQuant}</QTDE>");
                        sb.AppendLine($"                <PUNIT>{sValUnit}</PUNIT>");
                        sb.AppendLine("             </localFields>");
                        sb.AppendLine("             <foreingKey>");
                        sb.AppendLine($"                <PALMPV><![CDATA[{palmPv}]]></PALMPV>");
                        sb.AppendLine("             </foreingKey>");
                        sb.AppendLine("         </dataRow>");
                    }

                    sb.AppendLine("     </dataSet>");
                    sb.AppendLine("     <clientEventList/>");
                    sb.AppendLine("  </requestBody>");
                    sb.AppendLine("</serviceRequest>");

                    body = sb.ToString();

                    using var loteRequest = new HttpRequestMessage(HttpMethod.Post, url);
                    loteRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/xml"));
                    loteRequest.Content = new StringContent(body, Encoding.UTF8, "text/xml");
                    ApplyAuthHeaders(loteRequest, configuracao, modelo, SankhyaAuthScope.Default);

                    using var loteResponse = await client.SendAsync(loteRequest);
                    loteResponse.EnsureSuccessStatusCode();
                    responseBody = await loteResponse.Content.ReadAsStringAsync();
                    status = ExtrairStatus(responseBody);
                    if (status != "1")
                    {
                        lastItemError = DecodeStatusMessage(responseBody);
                        loteOk = false;
                        break;
                    }
                }

                if (!loteOk)
                {
                    if (tentativa < 2)
                    {
                        await ApagarItensAdZ39(configuration, palmPv);
                        continue;
                    }
                    return lastItemError;
                }

                int qtdAposInserir = await ObterQuantidadeItensAdZ39(configuration, palmPv);
                if (qtdAposInserir == expectedCount)
                {
                    itensOk = true;
                    break;
                }

                lastItemError = $"Quantidade de itens no Sankhya ({qtdAposInserir}) diferente do esperado ({expectedCount}).";
                await ApagarItensAdZ39(configuration, palmPv);
            }

            if (!itensOk)
            {
                return string.IsNullOrWhiteSpace(lastItemError) ? "Falha ao enviar itens ao Sankhya." : lastItemError;
            }

            url =
                modelo == "v2"
                    ? $"{baseUrl}mge/service.sbr?serviceName=CRUDServiceProvider.saveRecord&Application=DynaformLauncher&resourceID=br.com.sankhya.menu.adicional.AD_Z38"
                    : $"{baseUrl}mge/service.sbr?serviceName=CRUDServiceProvider.saveRecord&Application=DynaformLauncher&mgeSession={jsessionid}&resourceID=br.com.sankhya.menu.adicional.AD_Z38";
            sb.Clear();
            string sValor = pedido.CabecalhoPedidoVenda.Valor.ToString();
            sValor = sValor.Replace(",", ".");

            sb.AppendLine(@"<serviceRequest serviceName=""CRUDServiceProvider.saveRecord"">");
            sb.AppendLine(" <requestBody>");
            sb.AppendLine(@"    <dataSet rootEntity=""AD_Z38"" includePresentationFields=""S"" datasetid=""1659004301295_1"">");
            sb.AppendLine(@"        <entity path=""""><fieldset list=""*""/></entity>");
            sb.AppendLine(@"        <entity path=""Parceiro""><field name=""NOMEPARC""/></entity>");
            sb.AppendLine("         <dataRow>");
            sb.AppendLine("             <localFields>");
            sb.AppendLine($"                 <PALMPV><![CDATA[{pedido.CabecalhoPedidoVenda.PalmPV}]]></PALMPV>");
            sb.AppendLine($"                 <EMP>{pedido.CabecalhoPedidoVenda.Filial}</EMP>");
            sb.AppendLine($"                 <TIPPED>{pedido.CabecalhoPedidoVenda.TipPed}</TIPPED>");
            sb.AppendLine($"                 <VEND>{pedido.CabecalhoPedidoVenda.VendedorId.ToString()}</VEND>");
            sb.AppendLine($"                 <CLIENT>{pedido.CabecalhoPedidoVenda.ParceiroId.ToString()}</CLIENT>");
            sb.AppendLine($"                 <COND>{pedido.CabecalhoPedidoVenda.TipoNegociacaoId.ToString()}</COND>");
            sb.AppendLine($"                <DATA>{pedido.CabecalhoPedidoVenda.Data.ToString("dd/MM/yyyy")}</DATA>");
            sb.AppendLine($"                 <VALOR>{sValor}</VALOR>");
            sb.AppendLine($"                 <DTENTR>{pedido.CabecalhoPedidoVenda.DataEntrega.ToString("dd/MM/yyyy")}</DTENTR>");
            sb.AppendLine($"                 <OBS><![CDATA[{pedido.CabecalhoPedidoVenda.Observacao}]]></OBS>");
            sb.AppendLine("             </localFields>");
            sb.AppendLine("         </dataRow>");
            sb.AppendLine("     </dataSet>");
            sb.AppendLine("     <clientEventList/>");
            sb.AppendLine(" </requestBody>");
            sb.AppendLine("</serviceRequest>");

            body = sb.ToString();

            using var cabecalhoRequest = new HttpRequestMessage(HttpMethod.Post, url);
            cabecalhoRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/xml"));
            cabecalhoRequest.Content = new StringContent(body, Encoding.UTF8, "text/xml");
            ApplyAuthHeaders(cabecalhoRequest, configuracao, modelo, SankhyaAuthScope.Default);

            using var cabecalhoResponse = await client.SendAsync(cabecalhoRequest);
            cabecalhoResponse.EnsureSuccessStatusCode();
            responseBody = await cabecalhoResponse.Content.ReadAsStringAsync();
            status = ExtrairStatus(responseBody);

            if (status == "1")
            {
                result = "Sucesso";
            }
            else
            {
                result = DecodeStatusMessage(responseBody);
            }

            return result;
        }

        private static async Task<int> ObterQuantidadeItensAdZ39(IConfiguration configuration, string palmPv)
        {
            try
            {
                string sql = $"SELECT COUNT(1) AS QTD FROM AD_Z39 WHERE PALMPV = {ToSqlString(palmPv)}";
                QueryResponse resp = await executeQuery(configuration, sql);
                if (resp == null || resp.status != "1") return 0;
                if (resp.responseBody.rows == null || resp.responseBody.rows.Count == 0) return 0;
                if (resp.responseBody.rows[0] == null || resp.responseBody.rows[0].Count == 0) return 0;
                object valor = resp.responseBody.rows[0][0];
                if (valor == null) return 0;
                if (int.TryParse(valor.ToString(), out int qtd)) return qtd;
                if (decimal.TryParse(valor.ToString(), out decimal qtdDec)) return (int)qtdDec;
                return 0;
            }
            catch
            {
                return 0;
            }
        }

        private static async Task<bool> ApagarItensAdZ39(IConfiguration configuration, string palmPv)
        {
            try
            {
                string sql = $"DELETE FROM AD_Z39 WHERE PALMPV = {ToSqlString(palmPv)}";
                QueryResponse resp = await executeQuery(configuration, sql);
                return resp != null && resp.status == "1";
            }
            catch
            {
                return false;
            }
        }

        private static string ToSqlString(string value)
        {
            string safe = (value ?? "").Replace("'", "''");
            return $"'{safe}'";
        }

        private static string ExtrairStatus(string responseBody)
        {
            string status = responseBody.Substring(responseBody.IndexOf("status"), 9);
            return status.Substring(8, 1);
        }

        private static string DecodeStatusMessage(string responseBody)
        {
            var xmlSerializer = new XmlSerializer(typeof(PedidoVendaResponse));
            StringReader textReader = new StringReader(responseBody);
            var result2 = xmlSerializer.Deserialize(textReader);
            PedidoVendaResponse? pedRes = result2 as PedidoVendaResponse;
            string txtenc = pedRes?.statusMessage?.ToString() ?? "";

            if (string.IsNullOrWhiteSpace(txtenc))
            {
                return responseBody;
            }

            byte[] data = Convert.FromBase64String(txtenc);
            return Encoding.GetEncoding("ISO-8859-1").GetString(data);
        }

        public static async Task<bool> AtualizarTgfTabVigencia(
            IConfiguration configuration,
            int nuTab,
            DateTime dtVigor,
            DateTime dtAlter,
            SankhyaAuthScope scope = SankhyaAuthScope.RD)
        {
            if (nuTab <= 0) return false;

            Configuracao configuracao = obterConfiguracoes(configuration);
            var modelo = NormalizarLoginModelo(configuracao?.SankhyaLoginModelo);
            var baseUrl = ObterBaseUrl(configuracao, modelo);
            string url =
                modelo == "v2"
                    ? $"{baseUrl}mge/service.sbr?serviceName=CRUDServiceProvider.saveRecord&Application=DynaformLauncher"
                    : $"{baseUrl}mge/service.sbr?serviceName=CRUDServiceProvider.saveRecord&Application=DynaformLauncher&mgeSession={(scope == SankhyaAuthScope.RD ? jsessionidRD : jsessionid)}";

            string dtVigorFmt = dtVigor.ToString("dd/MM/yyyy HH:mm:ss");
            string dtAlterFmt = dtAlter.ToString("dd/MM/yyyy HH:mm:ss");

            StringBuilder sb = new StringBuilder();
            sb.AppendLine(@"<serviceRequest serviceName=""CRUDServiceProvider.saveRecord"">");
            sb.AppendLine("  <requestBody>");
            sb.AppendLine(@"    <dataSet rootEntity=""TGFTAB"" includePresentationFields=""N"" datasetid=""tgftab_update_vigencia"">");
            sb.AppendLine(@"      <entity path=""""><fieldset list=""NUTAB,DTVIGOR,DTALTER""/></entity>");
            sb.AppendLine("      <dataRow>");
            sb.AppendLine("        <localFields>");
            sb.AppendLine($"          <NUTAB>{nuTab}</NUTAB>");
            sb.AppendLine($"          <DTVIGOR>{dtVigorFmt}</DTVIGOR>");
            sb.AppendLine($"          <DTALTER>{dtAlterFmt}</DTALTER>");
            sb.AppendLine("        </localFields>");
            sb.AppendLine("      </dataRow>");
            sb.AppendLine("    </dataSet>");
            sb.AppendLine("    <clientEventList/>");
            sb.AppendLine("  </requestBody>");
            sb.AppendLine("</serviceRequest>");

            using var request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/xml"));
            request.Content = new StringContent(sb.ToString(), Encoding.UTF8, "text/xml");
            ApplyAuthHeaders(request, configuracao, modelo, scope);

            using var response = await client.SendAsync(request);
            var content = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode) return false;
            if (content.Contains(@"""status"":""1""", StringComparison.OrdinalIgnoreCase)) return true;
            if (content.Contains("status=\"1\"", StringComparison.OrdinalIgnoreCase)) return true;
            if (content.Contains("<status>1</status>", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

    }
}
