using Dapper;
using Microsoft.Extensions.Hosting;
using MySqlConnector;
using PortalGrupoAlyne.Model;
using SankhyaDtos = PortalGrupoAlyne.Model.Dtos.Sankhya;
using System;
using System.Globalization;
using System.Linq;

namespace PortalGrupoAlyne.Services
{
    public class SankhyaPedidoEnvioQueueWorker : BackgroundService
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<SankhyaPedidoEnvioQueueWorker> _logger;
        private readonly IServiceScopeFactory _scopeFactory;

        public SankhyaPedidoEnvioQueueWorker(IConfiguration configuration, ILogger<SankhyaPedidoEnvioQueueWorker> logger, IServiceScopeFactory scopeFactory)
        {
            _configuration = configuration;
            _logger = logger;
            _scopeFactory = scopeFactory;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ProcessarProximoPedidoAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Erro ao processar fila de envio de pedidos ao Sankhya.");
                }

                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            }
        }

        private async Task ProcessarProximoPedidoAsync(CancellationToken stoppingToken)
        {
            var connectionString = _configuration.GetConnectionString("DefaultConnection");
            await using var con = new MySqlConnection(connectionString);
            await con.OpenAsync(stoppingToken);

            var lockOk = await con.ExecuteScalarAsync<int>("SELECT GET_LOCK('SANKHYA_ENVIO_PEDIDO_VENDA', 0);");
            if (lockOk != 1)
            {
                return;
            }

            try
            {
                var conciliado = await TentarConciliarNumeroPedidoAsync(con, stoppingToken);
                if (conciliado)
                {
                    return;
                }

                var cabecalho = await con.QueryFirstOrDefaultAsync<CabecalhoPedidoVenda>(
                    @"SELECT *
                      FROM CabecalhoPedidoVenda
                      WHERE Status IN ('EmEnvio', 'AProcessar')
                      ORDER BY Data ASC, Id ASC
                      LIMIT 1;");

                if (cabecalho == null)
                {
                    return;
                }

                if (string.Equals(cabecalho.Status, "AProcessar", StringComparison.OrdinalIgnoreCase))
                {
                    var rows = await con.ExecuteAsync(
                        @"UPDATE CabecalhoPedidoVenda
                          SET Status = 'EmEnvio'
                          WHERE Id = @Id AND Status = 'AProcessar';",
                        new { cabecalho.Id });

                    if (rows == 0)
                    {
                        return;
                    }

                    cabecalho.Status = "EmEnvio";
                }

                var itens = (await con.QueryAsync<ItemPedidoVenda>(
                    @"SELECT *
                      FROM ItemPedidoVenda
                      WHERE PalMPV = @PalMPV AND (Inativo IS NULL OR Inativo <> 'S');",
                    new { PalMPV = cabecalho.PalMPV })).ToList();

                if (itens.Count == 0)
                {
                    var log = "Nenhum item ativo encontrado para envio.";
                    await con.ExecuteAsync(
                        @"UPDATE CabecalhoPedidoVenda
                          SET Status = 'Falhou',
                              Log_Envio = @Log
                          WHERE Id = @Id;",
                        new { cabecalho.Id, Log = log });
                    await NotificarFalhaAsync(cabecalho, log);
                    return;
                }

                if (cabecalho.Quant_Itens.HasValue && cabecalho.Quant_Itens.Value != itens.Count)
                {
                    var log = $"Quantidade de itens divergente. Cabeçalho: {cabecalho.Quant_Itens.Value}. Itens ativos no banco: {itens.Count}.";
                    await con.ExecuteAsync(
                        @"UPDATE CabecalhoPedidoVenda
                          SET Status = 'Falhou',
                              Log_Envio = @Log
                          WHERE Id = @Id;",
                        new
                        {
                            cabecalho.Id,
                            Log = log
                        });
                    await NotificarFalhaAsync(cabecalho, log);
                    return;
                }

                string? resultadoEnvio = null;
                string? numeroPedidoSankhya = null;
                try
                {
                    resultadoEnvio = await SankhyaService.ExecuteWithLoginLogout(_configuration, async () =>
                    {
                        var itensReq = itens.Select(i => new SankhyaDtos.ItemPedidoVenda
                        {
                            Id = i.Id,
                            Filial = i.Filial,
                            VendedorId = i.VendedorId,
                            PalMPV = i.PalMPV,
                            ProdutoId = i.ProdutoId,
                            Quant = Convert.ToDecimal(i.Quant ?? 0),
                            ValUnit = Convert.ToDecimal(i.ValUnit ?? 0),
                            ValTotal = Convert.ToDecimal(i.ValTotal ?? 0),
                            Baixado = i.Baixado
                        }).ToList();

                        var pedidoReq = new SankhyaDtos.PedidoVendaRequest
                        {
                            CabecalhoPedidoVenda = new SankhyaDtos.CabecalhoPedidoVenda
                            {
                                Id = cabecalho.Id,
                                Filial = cabecalho.Filial,
                                VendedorId = cabecalho.VendedorId,
                                PalmPV = cabecalho.PalMPV,
                                TipoNegociacaoId = cabecalho.TipoNegociacaoId,
                                TipPed = cabecalho.TipPed,
                                ParceiroId = cabecalho.ParceiroId,
                                Data = cabecalho.Data,
                                Valor = CalcularValorCabecalhoParaProcedure(itensReq),
                                DataEntrega = cabecalho.DataEntrega,
                                Observacao = cabecalho.Observacao
                            },
                            ItemPedidoVenda = itensReq
                        };

                        var envio = await SankhyaService.EnviarPedidoItensPrimeiro(_configuration, pedidoReq);
                        var resultado = envio?.ToString();

                        if (string.Equals(resultado, "Sucesso", StringComparison.OrdinalIgnoreCase))
                        {
                            var palSql = (cabecalho.PalMPV ?? "").Replace("'", "''");
                            var query = $"SELECT TOP 1 PEDIDO FROM AD_Z38 (NOLOCK) WHERE PALMPV = '{palSql}' AND PEDIDO IS NOT NULL AND LTRIM(RTRIM(PEDIDO)) <> ''";
                            for (var tentativaPedido = 0; tentativaPedido < 3; tentativaPedido++)
                            {
                                SankhyaDtos.QueryResponse respQuery = await SankhyaService.executeQuery(_configuration, query);
                                if (respQuery != null && respQuery.status == "1" && respQuery.responseBody.rows != null && respQuery.responseBody.rows.Count > 0)
                                {
                                    var row = respQuery.responseBody.rows[0];
                                    if (row != null && row.Count > 0)
                                    {
                                        var value = row[0];
                                        var vStr = value?.ToString();
                                        if (!string.IsNullOrWhiteSpace(vStr) && vStr != "0")
                                        {
                                            numeroPedidoSankhya = vStr;
                                            break;
                                        }
                                    }
                                }

                                if (tentativaPedido < 2)
                                {
                                    await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
                                }
                            }

                            if (string.IsNullOrWhiteSpace(numeroPedidoSankhya))
                            {
                                var queryExiste = $"SELECT TOP 1 PALMPV FROM AD_Z38 (NOLOCK) WHERE PALMPV = '{palSql}'";
                                SankhyaDtos.QueryResponse respExiste = await SankhyaService.executeQuery(_configuration, queryExiste);
                                var existe =
                                    respExiste != null &&
                                    respExiste.status == "1" &&
                                    respExiste.responseBody.rows != null &&
                                    respExiste.responseBody.rows.Count > 0;

                                if (existe)
                                {
                                    numeroPedidoSankhya = "Aguardando";
                                    return "Sucesso";
                                }

                                return "Envio retornou sucesso, mas o pedido não apareceu no Sankhya.";
                            }
                        }
                        return resultado;
                    });
                }
                catch (Exception ex)
                {
                    resultadoEnvio = ex.Message;
                }

                if (string.Equals(resultadoEnvio, "Sucesso", StringComparison.OrdinalIgnoreCase))
                {
                    var log = string.Equals(numeroPedidoSankhya, "Aguardando", StringComparison.OrdinalIgnoreCase)
                        ? BuildAguardandoPedidoLog(DateTime.UtcNow, 0)
                        : null;
                    await con.ExecuteAsync(
                        @"UPDATE CabecalhoPedidoVenda
                          SET Status = 'Enviado',
                              Log_Envio = @Log,
                              pedido = CASE
                                  WHEN @Pedido IS NULL OR TRIM(@Pedido) = '' THEN pedido
                                  WHEN @Pedido = 'Aguardando' AND pedido IS NOT NULL AND TRIM(pedido) <> '' AND TRIM(pedido) <> 'Aguardando' THEN pedido
                                  ELSE @Pedido
                              END
                          WHERE Id = @Id;",
                        new { cabecalho.Id, Pedido = numeroPedidoSankhya ?? "", Log = log });
                }
                else
                {
                    var log = resultadoEnvio ?? "Falhou";
                    await con.ExecuteAsync(
                        @"UPDATE CabecalhoPedidoVenda
                          SET Status = 'Falhou',
                              Log_Envio = @Log
                          WHERE Id = @Id;",
                        new { cabecalho.Id, Log = log });
                    await NotificarFalhaAsync(cabecalho, log);
                }
            }
            finally
            {
                await con.ExecuteAsync("DO RELEASE_LOCK('SANKHYA_ENVIO_PEDIDO_VENDA');");
            }
        }

        private static string BuildAguardandoPedidoLog(DateTime lastCheckUtc, int tentativas)
        {
            return $"AguardandoPedido|last={lastCheckUtc.ToString("O", CultureInfo.InvariantCulture)}|tent={tentativas}";
        }

        private static bool TryParseAguardandoPedidoLog(string? log, out DateTime lastCheckUtc, out int tentativas)
        {
            lastCheckUtc = default;
            tentativas = 0;
            if (string.IsNullOrWhiteSpace(log)) return false;
            var s = log.Trim();
            if (!s.StartsWith("AguardandoPedido|", StringComparison.OrdinalIgnoreCase)) return false;

            DateTime? last = null;
            int? tent = null;
            var parts = s.Split('|', StringSplitOptions.RemoveEmptyEntries);
            foreach (var p in parts)
            {
                var kv = p.Split('=', 2, StringSplitOptions.RemoveEmptyEntries);
                if (kv.Length != 2) continue;
                var key = kv[0].Trim();
                var val = kv[1].Trim();
                if (key.Equals("last", StringComparison.OrdinalIgnoreCase))
                {
                    if (DateTime.TryParse(val, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt))
                    {
                        last = dt.Kind == DateTimeKind.Utc ? dt : dt.ToUniversalTime();
                    }
                }
                else if (key.Equals("tent", StringComparison.OrdinalIgnoreCase))
                {
                    if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i))
                    {
                        tent = i;
                    }
                }
            }

            if (last == null) return false;
            lastCheckUtc = last.Value;
            tentativas = Math.Max(0, tent ?? 0);
            return true;
        }

        private async Task<bool> TentarConciliarNumeroPedidoAsync(MySqlConnection con, CancellationToken ct)
        {
            var cabecalho = await con.QueryFirstOrDefaultAsync<CabecalhoPedidoVenda>(
                new CommandDefinition(
                    @"SELECT *
                      FROM CabecalhoPedidoVenda
                      WHERE ((pedido IS NULL OR TRIM(pedido) = '') OR TRIM(pedido) = 'Aguardando')
                        AND PalMPV IS NOT NULL AND TRIM(PalMPV) <> ''
                        AND Status = 'Enviado'
                      ORDER BY CASE WHEN Status = 'Enviado' THEN 0 ELSE 1 END, Id
                      LIMIT 1;",
                    cancellationToken: ct));

            if (cabecalho == null) return false;

            var nowUtc = DateTime.UtcNow;
            if (TryParseAguardandoPedidoLog(cabecalho.Log_Envio, out var lastCheckUtc, out var tentativas))
            {
                var intervalSeconds = 180;
                if ((nowUtc - lastCheckUtc).TotalSeconds < intervalSeconds)
                {
                    return false;
                }
            }

            string? numeroPedidoSankhya = null;
            try
            {
                numeroPedidoSankhya = await SankhyaService.ExecuteWithLoginLogout(_configuration, async () =>
                {
                    var palSql = (cabecalho.PalMPV ?? "").Replace("'", "''");
                    var query = $"SELECT TOP 1 PEDIDO FROM AD_Z38 (NOLOCK) WHERE PALMPV = '{palSql}' AND PEDIDO IS NOT NULL AND LTRIM(RTRIM(PEDIDO)) <> ''";
                    SankhyaDtos.QueryResponse respQuery = await SankhyaService.executeQuery(_configuration, query);
                    if (respQuery != null && respQuery.status == "1" && respQuery.responseBody.rows != null && respQuery.responseBody.rows.Count > 0)
                    {
                        var row = respQuery.responseBody.rows[0];
                        if (row != null && row.Count > 0)
                        {
                            var vStr = row[0]?.ToString();
                            if (!string.IsNullOrWhiteSpace(vStr) && vStr != "0")
                            {
                                return vStr;
                            }
                        }
                    }
                    return null;
                }) as string;
            }
            catch
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(numeroPedidoSankhya))
            {
                if (!TryParseAguardandoPedidoLog(cabecalho.Log_Envio, out _, out var tentativasAtuais))
                {
                    tentativasAtuais = 0;
                }

                var tentativasNovas = tentativasAtuais < 5 ? tentativasAtuais + 1 : tentativasAtuais;
                var novoLog = BuildAguardandoPedidoLog(nowUtc, tentativasNovas);

                await con.ExecuteAsync(
                    new CommandDefinition(
                        @"UPDATE CabecalhoPedidoVenda
                          SET Log_Envio = @Log
                          WHERE Id = @Id;",
                        new { cabecalho.Id, Log = novoLog },
                        cancellationToken: ct));

                return false;
            }

            await con.ExecuteAsync(
                new CommandDefinition(
                    @"UPDATE CabecalhoPedidoVenda
                      SET Status = 'Enviado',
                          Log_Envio = NULL,
                          pedido = COALESCE(NULLIF(@Pedido, ''), pedido)
                      WHERE Id = @Id;",
                    new { cabecalho.Id, Pedido = numeroPedidoSankhya },
                    cancellationToken: ct));

            return true;
        }

        private async Task NotificarFalhaAsync(CabecalhoPedidoVenda cabecalho, string logErro)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var notificacao = scope.ServiceProvider.GetService<IEmailEnvioNotificacaoService>();
                if (notificacao == null)
                {
                    return;
                }

                await notificacao.NotificarFalhaPedidoSankhyaAsync(
                    cabecalho.PalMPV ?? "",
                    cabecalho.VendedorId,
                    cabecalho.ParceiroId,
                    logErro ?? "");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro ao notificar por email falha no envio do pedido ao Sankhya. PalMPV={PalMPV}", cabecalho?.PalMPV);
            }
        }

        private static decimal CalcularValorCabecalhoParaProcedure(IReadOnlyCollection<SankhyaDtos.ItemPedidoVenda> itens)
        {
            if (itens == null || itens.Count == 0) return 0m;

            decimal soma = 0m;
            foreach (var item in itens)
            {
                var vlrLinha = Math.Round(item.Quant * item.ValUnit, 2, MidpointRounding.AwayFromZero);
                soma += vlrLinha;
            }

            return Math.Round(soma, 2, MidpointRounding.AwayFromZero);
        }
    }
}
