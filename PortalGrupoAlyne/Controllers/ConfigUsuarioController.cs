using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PortalGrupoAlyne.Data;
using PortalGrupoAlyne.Model;
using System.Linq;

namespace PortalGrupoAlyne.Controllers
{
    [ApiExplorerSettings(IgnoreApi = true)]
    [Authorize]
    [Route("api/[controller]")]
    [ApiController]
    public class ConfigUsuarioController : ControllerBase
    {
        private readonly DataContext _context;

        public ConfigUsuarioController(DataContext context)
        {
            _context = context;
        }

        [HttpGet("usuario/{usuarioId}")]
        public IActionResult GetByUsuarioId(int usuarioId)
        {
            var config = _context.ConfigUsuario.FirstOrDefault(x => x.UsuarioId == usuarioId);
            if (config == null) return NotFound();
            return Ok(config);
        }

        [HttpPut("usuario/{usuarioId}")]
        public IActionResult UpsertByUsuarioId(int usuarioId, [FromBody] ConfigUsuario payload)
        {
            if (payload == null) return BadRequest();
            if (payload.UsuarioId != usuarioId) return BadRequest("UsuarioId inválido.");

            var existente = _context.ConfigUsuario.FirstOrDefault(x => x.UsuarioId == usuarioId);
            if (existente == null)
            {
                var novo = new ConfigUsuario
                {
                    UsuarioId = usuarioId,
                    Modo = payload.Modo,
                    RecebRapido = payload.RecebRapido,
                };
                _context.ConfigUsuario.Add(novo);
                _context.SaveChanges();
                return Ok(novo);
            }

            existente.Modo = payload.Modo;
            existente.RecebRapido = payload.RecebRapido;
            _context.ConfigUsuario.Update(existente);
            _context.SaveChanges();
            return Ok(existente);
        }
    }
}
