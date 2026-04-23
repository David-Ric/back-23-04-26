using Dapper;
using Microsoft.Extensions.Hosting;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using PortalGrupoAlyne.Data;
using System.Diagnostics;
using System.Globalization;

namespace PortalGrupoAlyne.Services
{
    public class SankhyaReceberDadosAgendadoWorker : BackgroundService
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<SankhyaReceberDadosAgendadoWorker> _logger;
        private readonly IServiceScopeFactory _scopeFactory;

        public SankhyaReceberDadosAgendadoWorker(
            IConfiguration configuration,
            ILogger<SankhyaReceberDadosAgendadoWorker> logger,
            IServiceScopeFactory scopeFactory)
        {
            _configuration = configuration;
            _logger = logger;
            _scopeFactory = scopeFactory;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            DateOnly? ultimoDiaExecutado = null;
            string? ultimoHorarioNormalizadoExecutado = null;
            string? ultimoHorarioConfigNormalizado = null;
            string? ultimoHorarioInvalido = null;

            _logger.LogInformation("SankhyaReceberDadosAgendadoWorker iniciado.");

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var horarioStr = await ObterHorarioReceberDadosAsync(stoppingToken);
                    if (string.IsNullOrWhiteSpace(horarioStr))
                    {
                        if (!string.IsNullOrWhiteSpace(ultimoHorarioConfigNormalizado))
                        {
                            _logger.LogInformation("Hr_Receber_Dados vazio; agendamento desativado.");
                            ultimoHorarioConfigNormalizado = null;
                            ultimoHorarioInvalido = null;
                        }
                        await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
                        continue;
                    }

                    if (!TryParseHorario(horarioStr, out var horario, out var horarioNormalizado))
                    {
                        if (!string.Equals(ultimoHorarioInvalido, horarioStr, StringComparison.Ordinal))
                        {
                            _logger.LogWarning("Hr_Receber_Dados inválido: {Hr_Receber_Dados}", horarioStr);
                            ultimoHorarioInvalido = horarioStr;
                        }
                        await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
                        continue;
                    }

                    if (!string.Equals(ultimoHorarioConfigNormalizado, horarioNormalizado, StringComparison.Ordinal))
                    {
                        _logger.LogInformation("Hr_Receber_Dados configurado para {Horario}.", horarioNormalizado);
                        ultimoHorarioConfigNormalizado = horarioNormalizado;
                        ultimoHorarioInvalido = null;
                    }

                    var agora = DateTime.Now;
                    var hoje = DateOnly.FromDateTime(agora);
                    var horarioHoje = agora.Date.Add(horario);
                    var jaExecutouHoje =
                        ultimoDiaExecutado == hoje &&
                        string.Equals(ultimoHorarioNormalizadoExecutado, horarioNormalizado, StringComparison.Ordinal);

                    if (agora >= horarioHoje && !jaExecutouHoje)
                    {
                        _logger.LogInformation("Disparando recebimento agendado do Sankhya ({Horario}).", horarioNormalizado);
                        await ExecutarRecebimentoAsync(stoppingToken);
                        ultimoDiaExecutado = hoje;
                        ultimoHorarioNormalizadoExecutado = horarioNormalizado;
                    }

                    await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Erro no agendamento de recebimento de dados do Sankhya.");
                    await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
                }
            }
        }

        private static bool TryParseHorario(string raw, out TimeSpan horario, out string horarioNormalizado)
        {
            var s = (raw ?? "").Trim();
            if (TimeSpan.TryParse(s, CultureInfo.InvariantCulture, out horario) || TimeSpan.TryParse(s, CultureInfo.CurrentCulture, out horario))
            {
                if (horario < TimeSpan.Zero)
                {
                    horarioNormalizado = s;
                    return false;
                }

                horario = new TimeSpan(horario.Hours, horario.Minutes, 0);
                horarioNormalizado = $"{horario.Hours:00}:{horario.Minutes:00}";
                return true;
            }

            if (TimeSpan.TryParseExact(s, @"hh\:mm", CultureInfo.InvariantCulture, out horario) ||
                TimeSpan.TryParseExact(s, @"h\:mm", CultureInfo.InvariantCulture, out horario) ||
                TimeSpan.TryParseExact(s, @"hh\:mm\:ss", CultureInfo.InvariantCulture, out horario) ||
                TimeSpan.TryParseExact(s, @"h\:mm\:ss", CultureInfo.InvariantCulture, out horario))
            {
                horario = new TimeSpan(horario.Hours, horario.Minutes, 0);
                horarioNormalizado = $"{horario.Hours:00}:{horario.Minutes:00}";
                return true;
            }

            horarioNormalizado = s;
            return false;
        }

        private async Task<string?> ObterHorarioReceberDadosAsync(CancellationToken stoppingToken)
        {
            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<DataContext>();
            var configuracao = await context.Configuracao.AsNoTracking().FirstOrDefaultAsync(c => c.Id == 1, stoppingToken);
            return configuracao?.Hr_Receber_Dados;
        }

        private async Task<HashSet<string>> ObterTabelasComSucessoHojeAsync(MySqlConnection con, int vendedorId, CancellationToken stoppingToken)
        {
            var inicio = DateTime.Today;
            var fim = inicio.AddDays(1);
            var rows = await con.QueryAsync<string>(
                new CommandDefinition(
                    @"SELECT Tabela
                      FROM SankhyaRecebimentoLog
                      WHERE VendedorId = @VendedorId
                        AND Sucesso = 1
                        AND CriadoEm >= @Inicio
                        AND CriadoEm < @Fim",
                    new { VendedorId = vendedorId, Inicio = inicio, Fim = fim },
                    cancellationToken: stoppingToken));
            return rows
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .Select(t => t.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        private async Task ExecutarRecebimentoAsync(CancellationToken stoppingToken)
        {
            var connectionString = _configuration.GetConnectionString("DefaultConnection");
            await using var con = new MySqlConnection(connectionString);
            await con.OpenAsync(stoppingToken);

            var podeLogar = true;
            try
            {
                var existe = await con.ExecuteScalarAsync<int>(
                    @"SELECT COUNT(1)
                      FROM information_schema.tables
                      WHERE table_schema = DATABASE()
                        AND table_name = 'SankhyaRecebimentoLog';");
                podeLogar = existe > 0;
                if (!podeLogar)
                {
                    _logger.LogError("Tabela SankhyaRecebimentoLog não encontrada no banco atual. Logs do recebimento agendado não serão gravados.");
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Falha ao verificar existência da tabela SankhyaRecebimentoLog.");
            }

            var lockOk = await con.ExecuteScalarAsync<int>("SELECT GET_LOCK('SANKHYA_RECEBER_DADOS_AGENDADO', 0);");
            if (lockOk != 1)
            {
                _logger.LogInformation("Recebimento agendado do Sankhya já está em execução em outra instância (GET_LOCK não obtido).");
                return;
            }

            try
            {
                _logger.LogInformation("Iniciando recebimento agendado do Sankhya.");
                using var scope = _scopeFactory.CreateScope();
                var context = scope.ServiceProvider.GetRequiredService<DataContext>();

                var vendedorIds = await context.Vendedor
                    .AsNoTracking()
                    .Where(v => v.Status == "S")
                    .Select(v => v.Id)
                    .OrderBy(id => id)
                    .ToListAsync(stoppingToken);

                if (vendedorIds.Count == 0)
                {
                    _logger.LogWarning("Nenhum vendedor encontrado para executar o recebimento agendado.");
                    return;
                }

                var tabelas = new[]
                {
                    "Vendedor",
                    "TipoNegociacao",
                    "Parceiro",
                    "GrupoProduto",
                    "Produto",
                    "TabelaPreco",
                    "TabelaPrecoAdicional",
                    "ItemTabela",
                    "TabelaPrecoParceiro",
                    "Titulo"
                };

                foreach (var vendedorId in vendedorIds)
                {
                    stoppingToken.ThrowIfCancellationRequested();
                    _logger.LogInformation("Recebendo dados Sankhya (agendado) para vendedor {VendedorId}.", vendedorId);

                    HashSet<string> tabelasJaOkHoje = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    if (podeLogar)
                    {
                        try
                        {
                            tabelasJaOkHoje = await ObterTabelasComSucessoHojeAsync(con, vendedorId, stoppingToken);
                        }
                        catch
                        {
                            tabelasJaOkHoje = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        }
                    }

                    foreach (var tabela in tabelas)
                    {
                        if (tabelasJaOkHoje.Contains(tabela)) continue;
                        stoppingToken.ThrowIfCancellationRequested();
                        var sw = Stopwatch.StartNew();
                        var response = await SankhyaReceberDadosService.processar(_configuration, tabela, vendedorId);
                        sw.Stop();
                        var responseStr = response?.ToString() ?? "";
                        var sucesso = string.Equals(responseStr, "Sucesso", StringComparison.OrdinalIgnoreCase);
                        if (!string.Equals(responseStr, "Sucesso", StringComparison.OrdinalIgnoreCase))
                        {
                            _logger.LogWarning("ReceberDados (agendado) retornou '{Response}' para tabela {Tabela} e vendedor {VendedorId}.", responseStr, tabela, vendedorId);
                        }

                        if (podeLogar)
                        {
                            await TentarInserirLogAsync(con, vendedorId, tabela, sucesso, responseStr, (int)sw.ElapsedMilliseconds, stoppingToken);
                        }
                    }
                }
            }
            finally
            {
                await con.ExecuteScalarAsync<int>("SELECT RELEASE_LOCK('SANKHYA_RECEBER_DADOS_AGENDADO');");
                _logger.LogInformation("Finalizado recebimento agendado do Sankhya.");
            }
        }

        private async Task TentarInserirLogAsync(
            MySqlConnection con,
            int vendedorId,
            string tabela,
            bool sucesso,
            string resposta,
            int duracaoMs,
            CancellationToken stoppingToken)
        {
            try
            {
                await con.ExecuteAsync(
                    @"INSERT INTO SankhyaRecebimentoLog
                      (CriadoEm, VendedorId, Tabela, Sucesso, Resposta, DuracaoMs)
                      VALUES (@CriadoEm, @VendedorId, @Tabela, @Sucesso, @Resposta, @DuracaoMs);",
                    new
                    {
                        CriadoEm = new DateTime(DateTime.Now.Year, DateTime.Now.Month, DateTime.Now.Day, DateTime.Now.Hour, DateTime.Now.Minute, 0),
                        VendedorId = vendedorId,
                        Tabela = tabela,
                        Sucesso = sucesso ? 1 : 0,
                        Resposta = resposta.Length > 1000 ? resposta.Substring(0, 1000) : resposta,
                        DuracaoMs = duracaoMs
                    });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Falha ao inserir log em SankhyaRecebimentoLog.");
            }
        }
    }
}
