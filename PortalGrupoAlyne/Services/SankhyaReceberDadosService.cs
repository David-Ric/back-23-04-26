using System.Text;
using System.Globalization;
using System.Text.Json;
using Dapper;
using Microsoft.Win32;
using MySqlConnector;
using PortalGrupoAlyne.Model;
using PortalGrupoAlyne.Model.Dtos.Sankhya;

namespace PortalGrupoAlyne.Services
{
    public class SankhyaReceberDadosService
    {
        static IConfiguration? _configuration;



        public static async Task<Object> processar(IConfiguration configuration, string tabela, int vendedorId)
        {
            try
            {
                _configuration = configuration;
                return await SankhyaService.ExecuteWithLoginLogout(configuration, SankhyaService.SankhyaAuthScope.RD,
                    async () => await ProcessarInterno(tabela, vendedorId));
            }
            catch (Exception e)
            {
                Console.WriteLine("error: " + e.Message);
                return "error: " + e.Message;
            }
        }

        public static async Task<Object> processarSemLogin(IConfiguration configuration, string tabela, int vendedorId)
        {
            try
            {
                _configuration = configuration;
                return await ProcessarInterno(tabela, vendedorId);
            }
            catch (Exception e)
            {
                Console.WriteLine("error: " + e.Message);
                return "error: " + e.Message;
            }
        }

        private static async Task<Object> ProcessarInterno(string tabela, int vendedorId)
        {
            DateTime AtualizadoEm;
            string? sql;
            string? chave;
            var inicioExecucao = NormalizarDataMinuto(DateTime.Now);
            var forcarCargaCompleta = tabela == "Parceiro"
                || tabela == "Titulo"
                || tabela == "TabelaPrecoParceiro"
                || tabela == "ItemTabela"
                || tabela == "TabelaPrecoAdicional"
                || tabela == "Produto";
            AtualizadoEm = forcarCargaCompleta ? new DateTime(1970, 1, 1, 1, 1, 1) : atualizadoEm(tabela);
            if (string.Equals(tabela, "Produto", StringComparison.OrdinalIgnoreCase))
            {
                sql = ObterSqlProduto();
                chave = "Id";
            }
            else
            {
                var integracao = obterIntegracaoSankhya(_configuration, tabela);
                sql = integracao.SqlObterSankhya;
                chave = integracao.ChaveTabelaPortal;
            }
            if (sql != null && chave != null)
            {
                sql = AjustarSqlRecebimento(tabela, sql, vendedorId);
                if (vendedorId > 0)
                {
                    sql = sql.Replace("$VendedorId", vendedorId.ToString());
                }
                else
                {
                    sql = sql.Replace("VEN.CODVEND = $VendedorId AND ", "");
                }
                sql = sql.Replace("$AtualizadoEm", AtualizadoEm.ToString("yyyyMMdd HH:mm:ss"));

                var resultado = await AtualizarTabela(sql, tabela, chave, vendedorId);
                if (resultado.StartsWith("Sucesso", StringComparison.OrdinalIgnoreCase))
                {
                    await TentarLimparObsoletosPosExecucaoAsync(tabela, vendedorId, inicioExecucao);
                }
                return (Object)resultado;
            }
            return (Object)"Sucesso";
        }

        private static string AjustarSqlRecebimento(string tabela, string sql, int vendedorId)
        {
            if (string.IsNullOrWhiteSpace(sql))
            {
                return sql;
            }

            if (string.Equals(tabela, "TabelaPreco", StringComparison.OrdinalIgnoreCase))
            {
                return ObterSqlTabelaPreco(vendedorId);
            }

            if (string.Equals(tabela, "TabelaPrecoParceiro", StringComparison.OrdinalIgnoreCase))
            {
                return GarantirFiltroTabelaPrecoAtiva(sql);
            }

            return sql;
        }
        private static string ObterSqlProduto()
        {
            return @"SELECT PRO.CODPROD Id, 
                        substring(PRO.DESCRPROD,1,60) as Nome,  
                        convert(int,SUBSTRING(RTRIM(CODGRUPOPROD),2,5)) GrupoProdutoId,
                        PRO.DTALTER AtualizadoEm,
                        PRO.CODVOL TipoUnid,
                        ISNULL(VOA.CODVOL,'UN') TipoUnid2,
                        ISNULL(VOA.QUANTIDADE,1) Conv,
                        isnull(IPI.PERCENTUAL,0) as AliIpi,
                        PRO.ATIVO Ativo
                    FROM sankhya.TGFPRO (NOLOCK) PRO
                    LEFT JOIN sankhya.TGFVOA (NOLOCK) VOA ON VOA.CODPROD = PRO.CODPROD AND VOA.ATIVO = 'S' AND VOA.AD_UNCOM = 'S'
                    LEFT JOIN sankhya.TGFIPI (NOLOCK) IPI ON IPI.CODIPI = PRO.CODIPI AND VOA.ATIVO = 'S'
                    WHERE PRO.CODPROD <> 0 AND PRO.USOPROD IN ('V','R')";
        }
        private static string GarantirFiltroTabelaPrecoAtiva(string sql)
        {
            if (!sql.Contains("JOIN TGFNTA", StringComparison.OrdinalIgnoreCase))
            {
                var joinVendedorIndex = sql.IndexOf("JOIN TGFVEN", StringComparison.OrdinalIgnoreCase);
                if (joinVendedorIndex >= 0)
                {
                    sql = sql.Insert(joinVendedorIndex,
                        "JOIN TGFNTA (NOLOCK) NTA ON NTA.CODTAB = PAEM.CODTAB\r\n                     ");
                }
            }

            if (!sql.Contains("NTA.ATIVO", StringComparison.OrdinalIgnoreCase))
            {
                sql += "\r\n                     AND ISNULL(NTA.ATIVO, 'N') = 'S'";
            }

            return sql;
        }
        private static string ObterSqlTabelaPreco(int vendedorId)
        {
            if (vendedorId > 0)
            {
                return @"SELECT NTA.CODTAB Id, 1 Codigo, RTRIM(LTRIM(NTA.NOMETAB)) Descricao, MAX(ISNULL(NTA.ATIVO, 'N')) Ativo, TAB.DTVIGOR DataInicial, '2070-01-01 01:01:01' DataFinal
                    FROM TGFNTA (NOLOCK) NTA
                    JOIN (SELECT CODTAB, MAX(DTVIGOR) DTVIGOR FROM TGFTAB (NOLOCK) GROUP BY CODTAB) TAB ON TAB.CODTAB = NTA.CODTAB
                    JOIN TGFPAEM (NOLOCK) PAEM ON PAEM.CODTAB = NTA.CODTAB
                                            AND PAEM.CODEMP IN (1,2,3)
                    JOIN TGFPAR (NOLOCK) PAR ON PAR.CODPARC = PAEM.CODPARC
                    JOIN TGFVEN (NOLOCK) VEN ON VEN.CODVEND = PAR.CODVEND 
                                            AND VEN.CODVEND = $VendedorId
                    GROUP BY NTA.CODTAB,TAB.CODTAB,RTRIM(LTRIM(NTA.NOMETAB)),TAB.DTVIGOR
                    ORDER BY 1";
            }

            return @"SELECT NTA.CODTAB Id, 1 Codigo, RTRIM(LTRIM(NTA.NOMETAB)) Descricao, MAX(ISNULL(NTA.ATIVO, 'N')) Ativo, TAB.DTVIGOR DataInicial, '2070-01-01 01:01:01' DataFinal
                    FROM TGFNTA (NOLOCK) NTA
                    JOIN (SELECT CODTAB, MAX(DTVIGOR) DTVIGOR FROM TGFTAB (NOLOCK) GROUP BY CODTAB) TAB ON TAB.CODTAB = NTA.CODTAB
                    JOIN TGFPAEM (NOLOCK) PAEM ON PAEM.CODTAB = NTA.CODTAB
                                            AND PAEM.CODEMP IN (1,2,3)
                    GROUP BY NTA.CODTAB,TAB.CODTAB,RTRIM(LTRIM(NTA.NOMETAB)),TAB.DTVIGOR
                    ORDER BY 1";
        }
        public static string limpaTb(string table, string condicao)
        {
            try
            {
                string MySqlCon = _configuration.GetConnectionString("DefaultConnection");
                using var con = new MySqlConnection(MySqlCon);
                con.Open();
                string sql = $"delete FROM {table} where {condicao}";
                con.Execute(sql);
                con.Close();
            }
            catch (Exception e)
            {
                Console.WriteLine("error" + e.Message);
            }
            return "Sucesso";
        }

        private static DateTime NormalizarDataMinuto(DateTime dt)
        {
            return new DateTime(dt.Year, dt.Month, dt.Day, dt.Hour, dt.Minute, 0);
        }

        private static async Task TentarLimparObsoletosPosExecucaoAsync(string tabela, int vendedorId, DateTime inicioExecucao)
        {
            if (string.Equals(tabela, "TabelaPreco", StringComparison.OrdinalIgnoreCase))
            {
                if (vendedorId > 0)
                {
                    return;
                }

                try
                {
                    string mySqlCon = _configuration.GetConnectionString("DefaultConnection");
                    await using var con = new MySqlConnection(mySqlCon);
                    await con.OpenAsync();
                    var sql = @"UPDATE TabelaPreco
                                SET Ativo = 'N'
                                WHERE AtualizadoEmSankhya IS NULL OR AtualizadoEmSankhya < @InicioExecucao;";
                    await con.ExecuteAsync(sql, new { InicioExecucao = inicioExecucao });
                }
                catch (Exception ex)
                {
                    Console.WriteLine("Falha ao inativar tabelas obsoletas: " + ex.Message);
                }
                return;
            }

            if (vendedorId <= 0 && !string.Equals(tabela, "Produto", StringComparison.OrdinalIgnoreCase)) return;

            var condicao = tabela switch
            {
                "Produto" => "1=1",
                "Parceiro" => "VendedorId = @VendedorId",
                "Titulo" => "ParceiroId IN (SELECT id FROM Parceiro WHERE VendedorId = @VendedorId)",
                "TabelaPrecoParceiro" => "ParceiroId IN (SELECT id FROM Parceiro WHERE VendedorId = @VendedorId)",
                "ItemTabela" => @"TabelaPrecoId IN (
                                    SELECT TabelaPrecoId
                                    FROM TabelaPrecoParceiro
                                    WHERE ParceiroId IN (SELECT id FROM Parceiro WHERE VendedorId = @VendedorId)
                                  )",
                "TabelaPrecoAdicional" => "ParceiroId IN (SELECT id FROM Parceiro WHERE VendedorId = @VendedorId)",
                _ => null
            };

            if (string.IsNullOrWhiteSpace(condicao)) return;

            try
            {
                string MySqlCon = _configuration.GetConnectionString("DefaultConnection");
                await using var con = new MySqlConnection(MySqlCon);
                await con.OpenAsync();
                var sql =
                    $@"DELETE FROM {tabela}
                       WHERE {condicao}
                         AND (AtualizadoEmSankhya IS NULL OR AtualizadoEmSankhya < @InicioExecucao);";
                await con.ExecuteAsync(sql, new { VendedorId = vendedorId, InicioExecucao = inicioExecucao });
            }
            catch (Exception ex)
            {
                Console.WriteLine("Falha ao limpar obsoletos pós execução: " + ex.Message);
            }
        }

        public static IntegracaoSankhya obterIntegracaoSankhya(IConfiguration configuration, string tabelaPortal)
        {
            string MySqlCon = configuration.GetConnectionString("DefaultConnection");
            using var con = new MySqlConnection(MySqlCon);
            con.Open();
            IntegracaoSankhya integracaoSankhya = con.QueryFirst<IntegracaoSankhya>(
                "SELECT * FROM IntegracaoSankhya WHERE TabelaPortal=@TabelaPortal", new { TabelaPortal = tabelaPortal });
            con.Close();
            return integracaoSankhya;
        }

        public static async Task<string> AtualizarTabela(string sql, string table, string key, int vendedorId)
        {
            List<IList<object>> registrosProcessados = new List<IList<object>>();

            try
            {
                Console.WriteLine(sql);
                QueryResponse data = await SankhyaService.executeQuery(_configuration, sql, SankhyaService.SankhyaAuthScope.RD);
                if (data != null)
                {
                    if (data.status == "1")
                    {
                        IList<QueryFieldsMetadata> fieldsMetadata = data.responseBody.fieldsMetadata;
                        IList<IList<object>> rows = data.responseBody.rows;

                        if (rows != null)
                        {
                            if (string.Equals(table, "Parceiro", StringComparison.OrdinalIgnoreCase)
                                && vendedorId > 0
                                && rows.Count == 0)
                            {
                                return $"error: Nenhum Parceiro retornado para o vendedor {vendedorId}.";
                            }
                            registrosProcessados.AddRange(rows.Select(row => row.ToList()));

                            string MySqlCon = _configuration.GetConnectionString("DefaultConnection");
                            using (var con = new MySqlConnection(MySqlCon))
                            {
                                con.Open();
                                List<(string Sql, int RowIndex, IList<object> Row)> sqlStatements = new List<(string, int, IList<object>)>();
                                var erros = new List<string>();
                                var inseridosOuAtualizados = 0;
                                var falhas = 0;
                                var ignorados = 0;
                                for (int i = 0; i < rows.Count; i++)
                                {
                                    try
                                    {
                                        string where = "";
                                        int qtdCol = fieldsMetadata.Count;
                                        string fieldsValues = "";
                                        string fields = "";
                                        string values = "";
                                        IList<object> row = rows[i];
                                        int? itemTabelaIdProd = null;

                                        bool hasNullFields = false;

                                        for (int j = 0; j < qtdCol; j++)
                                        {
                                            QueryFieldsMetadata field = fieldsMetadata[j];
                                            string name = field.name;
                                            object value = row[j];

                                            if (string.Equals(name, "AtualizadoEmSankhya", StringComparison.OrdinalIgnoreCase))
                                            {
                                                continue;
                                            }

                                            if (string.Equals(table, "ItemTabela", StringComparison.OrdinalIgnoreCase)
                                                && string.Equals(name, "IdProd", StringComparison.OrdinalIgnoreCase)
                                                && value != null
                                                && int.TryParse(value.ToString(), out var idProd))
                                            {
                                                itemTabelaIdProd = idProd;
                                            }

                                            if ((field.userType?.Equals("I") ?? false) && value == null)
                                            {
                                                Console.WriteLine("Registro não inserido: " + string.Join(", ", row));
                                                hasNullFields = true;
                                                break;
                                            }

                                            string sqlValue;
                                            if (value == null)
                                            {
                                                sqlValue = "NULL";
                                            }
                                            else if (field.userType == "H")
                                            {
                                                if (DateTime.TryParseExact(
                                                    value.ToString(),
                                                    "ddMMyyyy HH:mm:ss",
                                                    CultureInfo.InvariantCulture,
                                                    DateTimeStyles.None,
                                                    out var dt))
                                                {
                                                    sqlValue = $"'{dt:yyyy-MM-dd HH:mm:ss}'";
                                                }
                                                else
                                                {
                                                    var s = value.ToString()?.Trim()?.Replace("'", "''");
                                                    sqlValue = $"'{s}'";
                                                }
                                            }
                                            else if (field.userType == "N" || field.userType == "I")
                                            {
                                                var raw = value.ToString();
                                                if (decimal.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var numInv))
                                                {
                                                    sqlValue = numInv.ToString(CultureInfo.InvariantCulture);
                                                }
                                                else if (decimal.TryParse(raw, NumberStyles.Any, CultureInfo.GetCultureInfo("pt-BR"), out var numPt))
                                                {
                                                    sqlValue = numPt.ToString(CultureInfo.InvariantCulture);
                                                }
                                                else if (value is IFormattable formattable && value is not string)
                                                {
                                                    sqlValue = formattable.ToString(null, CultureInfo.InvariantCulture);
                                                }
                                                else
                                                {
                                                    sqlValue = raw?.Trim() ?? "NULL";
                                                }
                                            }
                                            else if (value is DateTime dtValue)
                                            {
                                                sqlValue = $"'{dtValue:yyyy-MM-dd HH:mm:ss}'";
                                            }
                                            else if (value is IFormattable formattable && value is not string)
                                            {
                                                sqlValue = formattable.ToString(null, CultureInfo.InvariantCulture);
                                            }
                                            else
                                            {
                                                var s = value.ToString()?.Trim()?.Replace("'", "''");
                                                sqlValue = $"'{s}'";
                                            }

                                            fieldsValues += $"{name}={sqlValue},";
                                            fields += $"{name},";
                                            values += $"{sqlValue},";
                                            if (key != null)
                                            {
                                                string[] keydata = key.Split(',');
                                                if (keydata.Contains(name))
                                                {
                                                    var whereValue = sqlValue;
                                                    if (whereValue.Length == 0)
                                                    {
                                                        whereValue = "NULL";
                                                    }
                                                    where += $"{name} = {whereValue} AND ";
                                                }
                                            }
                                        }
                                        if (hasNullFields)
                                        {
                                            ignorados++;
                                            if (erros.Count < 10)
                                            {
                                                erros.Add($"Linha {i + 1}: campos obrigatórios nulos.");
                                            }
                                            continue;
                                        }

                                        if (string.Equals(table, "ItemTabela", StringComparison.OrdinalIgnoreCase)
                                            && itemTabelaIdProd.HasValue
                                            && !RegistroExiste(con, "Produto", "Id", itemTabelaIdProd.Value))
                                        {
                                            ignorados++;
                                            if (erros.Count < 10)
                                            {
                                                erros.Add($"Linha {i + 1}: Produto {itemTabelaIdProd.Value} inexistente no banco local.");
                                            }
                                            continue;
                                        }

                                        fieldsValues = fieldsValues.TrimEnd(',');
                                        fields = fields.TrimEnd(',');
                                        values = values.TrimEnd(',');
                                        if (where.Count() > 0)
                                        {
                                            if (where.EndsWith(" AND "))
                                            {
                                                where = where.Substring(0, where.Length - 5);
                                            }
                                            var cSql = "";
                                            string query = $"SELECT {key} FROM {table} WHERE {where}";
                                            string chave = con.ExecuteScalar<string>(query);
                                            if (chave != null)
                                            {
                                                var setAtualizadoEmSankhya = "AtualizadoEmSankhya=DATE_FORMAT(NOW(), '%Y-%m-%d %H:%i:00')";
                                                if (string.IsNullOrWhiteSpace(fieldsValues))
                                                    cSql = $"UPDATE {table} SET {setAtualizadoEmSankhya} WHERE {where}";
                                                else
                                                    cSql = $"UPDATE {table} SET {fieldsValues},{setAtualizadoEmSankhya} WHERE {where}";
                                            }
                                            else
                                            {
                                                var campos = fields.Length > 0 ? $"{fields},AtualizadoEmSankhya" : "AtualizadoEmSankhya";
                                                var vals = values.Length > 0 ? $"{values},DATE_FORMAT(NOW(), '%Y-%m-%d %H:%i:00')" : "DATE_FORMAT(NOW(), '%Y-%m-%d %H:%i:00')";
                                                cSql = $"INSERT INTO {table} ({campos}) VALUES({vals})";
                                            }
                                            sqlStatements.Add((cSql, i, row));
                                        }
                                    }
                                    catch (Exception ex)
                                    {
                                        falhas++;
                                        if (erros.Count < 10)
                                        {
                                            erros.Add($"Linha {i + 1}: {ex.Message}");
                                        }
                                    }
                                }
                                foreach (var s in sqlStatements)
                                {
                                    try
                                    {
                                        con.Execute(s.Sql);
                                        inseridosOuAtualizados++;
                                    }
                                    catch (Exception ex)
                                    {
                                        falhas++;
                                        if (erros.Count < 10)
                                        {
                                            erros.Add($"Linha {s.RowIndex + 1}: {ex.Message}");
                                        }
                                    }
                                }
                                con.Close();

                                if (falhas > 0 || ignorados > 0)
                                {
                                    var resumo = $"Sucesso com {falhas} falhas e {ignorados} ignorados (Vendedor {vendedorId}, Tabela {table}).";
                                    if (erros.Count > 0)
                                    {
                                        resumo += " Exemplos: " + string.Join(" | ", erros);
                                    }
                                    return resumo;
                                }
                            }
                        }
                    }
                    else
                    {
                        Console.WriteLine("Erro: " + data?.statusMessage);
                        return "error: " + (data?.statusMessage ?? "Erro ao executar query no Sankhya.");
                    }
                }
            }


            catch (Exception e)
            {
                Console.WriteLine("Erro: " + e.Message);
                return "error: " + e.Message;
            }

            return "Sucesso";
        }

        public static async Task<string> AtualizarTabelaPosErro(string sql, string table, string key)
        {
            List<IList<object>> registrosProcessados = new List<IList<object>>();

            try
            {
                Console.WriteLine(sql);
                QueryResponse data = await SankhyaService.executeQuery(_configuration, sql, SankhyaService.SankhyaAuthScope.RD);
                if (data != null)
                {
                    if (data.status == "1")
                    {
                        IList<QueryFieldsMetadata> fieldsMetadata = data.responseBody.fieldsMetadata;
                        IList<IList<object>> rows = data.responseBody.rows;

                        if (rows != null)
                        {
                            registrosProcessados.AddRange(rows.Select(row => row.ToList()));

                            string MySqlCon = _configuration.GetConnectionString("DefaultConnection");
                            using (var con = new MySqlConnection(MySqlCon))
                            {
                                con.Open();
                                List<string> sqlStatements = new List<string>(); // Lista para armazenar as instruções SQL
                                for (int i = 0; i < rows.Count; i++)
                                {
                                    string where = "";
                                    int qtdCol = fieldsMetadata.Count;
                                    string fieldsValues = "";
                                    string fields = "";
                                    string values = "";
                                    IList<object> row = rows[i];
                                    int? itemTabelaIdProd = null;

                                    bool hasNullFields = false;

                                    for (int j = 0; j < qtdCol; j++)
                                    {
                                        QueryFieldsMetadata field = fieldsMetadata[j];
                                        string name = field.name;
                                        object value = row[j];

                                        if (string.Equals(name, "AtualizadoEmSankhya", StringComparison.OrdinalIgnoreCase))
                                        {
                                            continue;
                                        }

                                        if (string.Equals(table, "ItemTabela", StringComparison.OrdinalIgnoreCase)
                                            && string.Equals(name, "IdProd", StringComparison.OrdinalIgnoreCase)
                                            && value != null
                                            && int.TryParse(value.ToString(), out var idProd))
                                        {
                                            itemTabelaIdProd = idProd;
                                        }

                                        if ((field.userType?.Equals("I") ?? false) && value == null)
                                        {
                                            Console.WriteLine("Registro não inserido: " + string.Join(", ", row));
                                            hasNullFields = true; // Marca que há campos nulos
                                            break;
                                        }

                                        string sqlValue;
                                        if (value == null)
                                        {
                                            sqlValue = "NULL";
                                        }
                                        else if (field.userType == "H")
                                        {
                                            if (DateTime.TryParseExact(
                                                value.ToString(),
                                                "ddMMyyyy HH:mm:ss",
                                                CultureInfo.InvariantCulture,
                                                DateTimeStyles.None,
                                                out var dt))
                                            {
                                                sqlValue = $"'{dt:yyyy-MM-dd HH:mm:ss}'";
                                            }
                                            else
                                            {
                                                var s = value.ToString()?.Trim()?.Replace("'", "''");
                                                sqlValue = $"'{s}'";
                                            }
                                        }
                                        else if (field.userType == "N" || field.userType == "I")
                                        {
                                            var raw = value.ToString();
                                            if (decimal.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var numInv))
                                            {
                                                sqlValue = numInv.ToString(CultureInfo.InvariantCulture);
                                            }
                                            else if (decimal.TryParse(raw, NumberStyles.Any, CultureInfo.GetCultureInfo("pt-BR"), out var numPt))
                                            {
                                                sqlValue = numPt.ToString(CultureInfo.InvariantCulture);
                                            }
                                            else if (value is IFormattable formattable && value is not string)
                                            {
                                                sqlValue = formattable.ToString(null, CultureInfo.InvariantCulture);
                                            }
                                            else
                                            {
                                                sqlValue = raw?.Trim() ?? "NULL";
                                            }
                                        }
                                        else if (value is DateTime dtValue)
                                        {
                                            sqlValue = $"'{dtValue:yyyy-MM-dd HH:mm:ss}'";
                                        }
                                        else if (value is IFormattable formattable && value is not string)
                                        {
                                            sqlValue = formattable.ToString(null, CultureInfo.InvariantCulture);
                                        }
                                        else
                                        {
                                            var s = value.ToString()?.Trim()?.Replace("'", "''");
                                            sqlValue = $"'{s}'";
                                        }

                                        fieldsValues += $"{name}={sqlValue},";
                                        fields += $"{name},";
                                        values += $"{sqlValue},";
                                        if (key != null)
                                        {
                                            string[] keydata = key.Split(',');
                                            if (keydata.Contains(name))
                                            {
                                                var whereValue = sqlValue;
                                                if (whereValue.Length == 0)
                                                {
                                                    whereValue = "NULL";
                                                }
                                                where += $"{name} = {whereValue} AND ";
                                            }
                                        }
                                    }
                                    if (hasNullFields) // Verifica se há campos nulos
                                        continue; // continua apos acar o erro

                                    if (string.Equals(table, "ItemTabela", StringComparison.OrdinalIgnoreCase)
                                        && itemTabelaIdProd.HasValue
                                        && !RegistroExiste(con, "Produto", "Id", itemTabelaIdProd.Value))
                                    {
                                        continue;
                                    }

                                    fieldsValues = fieldsValues.TrimEnd(',');
                                    fields = fields.TrimEnd(',');
                                    values = values.TrimEnd(',');
                                    if (where.Count() > 0)
                                    {
                                        if (where.EndsWith(" AND "))
                                        {
                                            where = where.Substring(0, where.Length - 5);
                                        }
                                        var cSql = "";
                                        string query = $"SELECT {key} FROM {table} WHERE {where}";
                                        Console.WriteLine(query);
                                        string chave = con.ExecuteScalar<string>(query);
                                        if (chave != null)
                                        {
                                            var setAtualizadoEmSankhya = "AtualizadoEmSankhya=DATE_FORMAT(NOW(), '%Y-%m-%d %H:%i:00')";
                                            if (string.IsNullOrWhiteSpace(fieldsValues))
                                                cSql = $"UPDATE {table} SET {setAtualizadoEmSankhya} WHERE {where}";
                                            else
                                                cSql = $"UPDATE {table} SET {fieldsValues},{setAtualizadoEmSankhya} WHERE {where}";
                                        }
                                        else
                                        {
                                            var campos = fields.Length > 0 ? $"{fields},AtualizadoEmSankhya" : "AtualizadoEmSankhya";
                                            var vals = values.Length > 0 ? $"{values},DATE_FORMAT(NOW(), '%Y-%m-%d %H:%i:00')" : "DATE_FORMAT(NOW(), '%Y-%m-%d %H:%i:00')";
                                            cSql = $"INSERT INTO {table} ({campos}) VALUES({vals})";
                                        }
                                        Console.WriteLine(cSql);
                                        sqlStatements.Add(cSql); // Adiciona a instrução SQL à li
                                    }
                                }

                                foreach (var sqlStatement in sqlStatements)
                                {
                                    int resultado = con.Execute(sqlStatement);
                                }

                                con.Close();
                            }
                        }
                    }
                    else
                    {
                        Console.WriteLine("Erro: " + data?.statusMessage);
                    }
                }
            }


            catch (Exception e)
            {

            }

            return "Sucesso";
        }

        private static bool RegistroExiste(MySqlConnection con, string tabela, string coluna, int valor)
        {
            var sql = $"SELECT 1 FROM {tabela} WHERE {coluna} = @Valor LIMIT 1";
            return con.ExecuteScalar<int?>(sql, new { Valor = valor }).HasValue;
        }

        private static bool IsIntegerField(QueryFieldsMetadata field, object value)
        {
            if (value == null)
            {
                return IsNumericType(field);
            }
            return false;
        }


        private static bool IsNumericType(QueryFieldsMetadata field)
        {
            string fieldType = field.GetType().Name.ToLower();
            return fieldType.Contains("int") || fieldType.Contains("decimal") || fieldType.Contains("double");
        }

        /// <summary>
        /// Sincronização isolada para Orçamento: Produto (opcional) + ItemTabela só por CODTAB (sem vendedor/parceiro).
        /// </summary>
        public static async Task<object> processarOrcamentoTabelaPreco(IConfiguration configuration, int tabelaPrecoPortalId, bool includeProduto)
        {
            try
            {
                _configuration = configuration;
                return await SankhyaService.ExecuteWithLoginLogout(configuration, SankhyaService.SankhyaAuthScope.RD, async () =>
                {
                    object? rProd = null;
                    if (includeProduto)
                    {
                        rProd = await processarSemLogin(configuration, "Produto", 0);
                    }

                    var rItem = await ProcessarItemTabelaSomenteTabelaPrecoAsync(tabelaPrecoPortalId);
                    return new { produto = rProd, itemTabela = rItem };
                });
            }
            catch (Exception e)
            {
                Console.WriteLine("processarOrcamentoTabelaPreco: " + e.Message);
                return "error: " + e.Message;
            }
        }

        /// <summary>
        /// Itens da tabela de preço apenas por CODTAB (vigência atual), sem TGFPAEM/TGFPAR/TGFVEN.
        /// </summary>
        private static string ObterSqlItemTabelaOrcamento(int codTab)
        {
            return $@"SELECT TAB.CODTAB TabelaPrecoId, EXC.CODPROD IdProd, EXC.VLRVENDA Preco,
                    ISNULL(EXC.AD_DTALTER, '1970-01-01 01:01:02') AtualizadoEm
                    FROM TGFTAB (NOLOCK) TAB
                    JOIN TGFNTA (NOLOCK) NTA ON NTA.CODTAB = TAB.CODTAB
                    JOIN TGFEXC (NOLOCK) EXC ON EXC.NUTAB = TAB.NUTAB
                    JOIN TGFPRO (NOLOCK) PRO ON PRO.CODPROD = EXC.CODPROD
                    WHERE TAB.CODTAB = {codTab}
                    AND TAB.NUTAB = (
                        SELECT TOP 1 T2.NUTAB
                        FROM TGFTAB (NOLOCK) T2
                        WHERE T2.CODTAB = {codTab}
                        AND CONVERT(DATE, T2.DTVIGOR) <= CONVERT(DATE, GETDATE())
                        ORDER BY T2.DTVIGOR DESC
                    )
                    ORDER BY TAB.CODTAB, PRO.CODPROD";
        }

        private static async Task<object> ProcessarItemTabelaSomenteTabelaPrecoAsync(int tabelaPrecoPortalId)
        {
            string? mySqlCon = _configuration?.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(mySqlCon))
            {
                return "error: Connection string não configurada.";
            }

            await using var con = new MySqlConnection(mySqlCon);
            await con.OpenAsync();

            var id = await con.ExecuteScalarAsync<int?>(
                "SELECT Id FROM TabelaPreco WHERE Id = @Id LIMIT 1",
                new { Id = tabelaPrecoPortalId });

            if (!id.HasValue)
            {
                return "error: Tabela de preço não encontrada.";
            }

            var codTab = id.Value;

            await con.ExecuteAsync(
                "DELETE FROM ItemTabela WHERE TabelaPrecoId = @TabelaPrecoId",
                new { TabelaPrecoId = codTab });

            var integracao = obterIntegracaoSankhya(_configuration!, "ItemTabela");
            if (string.IsNullOrWhiteSpace(integracao.ChaveTabelaPortal))
            {
                return "error: Chave ItemTabela não configurada (IntegracaoSankhya).";
            }

            var sql = ObterSqlItemTabelaOrcamento(codTab);

            return await AtualizarTabela(sql, "ItemTabela", integracao.ChaveTabelaPortal, 0);
        }









        public static DateTime atualizadoEm(string table)
        {
            DateTime AtualizadoEm = DateTime.Now;
            try
            {
                string MySqlCon = _configuration.GetConnectionString("DefaultConnection");
                using var con = new MySqlConnection(MySqlCon);
                con.Open();
                string sql = $"SELECT COALESCE(MAX(AtualizadoEm),'1970-01-01 01:01:01') AtualizadoEm FROM {table}";
                AtualizadoEm = con.ExecuteScalar<DateTime>(sql);
                con.Close();
            }
            catch (Exception e)
            {
                Console.WriteLine("error" + e.Message);
            }
            return AtualizadoEm;
        }
    }
}
