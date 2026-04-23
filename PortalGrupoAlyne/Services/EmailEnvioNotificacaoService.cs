using Microsoft.EntityFrameworkCore;
using PortalGrupoAlyne.Infra.Services;
using PortalGrupoAlyne.Model;

namespace PortalGrupoAlyne.Services
{
    public interface IEmailEnvioNotificacaoService
    {
        Task NotificarFalhaPedidoSankhyaAsync(string palmpv, int vendedorId, int parceiroId, string logErro);
    }

    public class EmailEnvioNotificacaoService : IEmailEnvioNotificacaoService
    {
        private readonly DataContext _context;
        private readonly IMailService _mailService;

        public EmailEnvioNotificacaoService(DataContext context, IMailService mailService)
        {
            _context = context;
            _mailService = mailService;
        }

        public async Task NotificarFalhaPedidoSankhyaAsync(string palmpv, int vendedorId, int parceiroId, string logErro)
        {
            var destinos = await _context.EmailEnvio.AsNoTracking()
                .Select(e => e.Email)
                .ToListAsync();

            var emails = (destinos ?? new List<string>())
                .Where(e => !string.IsNullOrWhiteSpace(e))
                .Select(e => e.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (emails.Count == 0)
            {
                var emailUsuarioVendedor = await _context.Usuario.AsNoTracking()
                    .Where(u => u.Username == vendedorId.ToString())
                    .Select(u => u.Email)
                    .FirstOrDefaultAsync();

                var fallback = (emailUsuarioVendedor ?? "").Trim();
                if (!string.IsNullOrWhiteSpace(fallback))
                {
                    emails.Add(fallback);
                }
            }

            if (emails.Count == 0)
            {
                return;
            }

            var vendedorNome = await _context.Vendedor.AsNoTracking()
                .Where(v => v.Id == vendedorId)
                .Select(v => v.Nome)
                .FirstOrDefaultAsync();

            var parceiroNome = await _context.Parceiro.AsNoTracking()
                .Where(p => (p.codParceiro.HasValue && p.codParceiro.Value == parceiroId) || p.id == parceiroId)
                .Select(p => p.Nome)
                .FirstOrDefaultAsync();

            var vNome = string.IsNullOrWhiteSpace(vendedorNome) ? vendedorId.ToString() : $"{vendedorNome} ({vendedorId})";
            var pNome = string.IsNullOrWhiteSpace(parceiroNome) ? parceiroId.ToString() : $"{parceiroNome} ({parceiroId})";

            var safeLog = (logErro ?? "").Replace("<", "&lt;").Replace(">", "&gt;");

            var emailBody = $@"<div style='background-color: #a5bef7; padding: 20px; border-radius: 5px; width:520px'>
<h1>Falha ao enviar pedido ao Sankhya</h1>
<p><b>PalMPV:</b> {palmpv}</p>
<p><b>Vendedor:</b> {vNome}</p>
<p><b>Cliente (Parceiro):</b> {pNome}</p>
<h3>Log do erro</h3>
<pre style='white-space: pre-wrap; background:#fff; padding:12px; border-radius:5px; border:1px solid #d0d7de'>{safeLog}</pre>
</div>";

            var emailSend = new SendMailViewModel
            {
                Emails = emails.ToArray(),
                Subject = $"PGA - Falha envio Sankhya (PalMPV {palmpv})",
                Body = emailBody,
                IsHtml = true
            };

            await _mailService.SendMailAsync(emailSend);
        }
    }
}
