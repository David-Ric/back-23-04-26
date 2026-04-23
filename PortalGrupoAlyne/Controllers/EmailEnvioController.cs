using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PortalGrupoAlyne.Model;
using PortalGrupoAlyne.Model.Dtos;

namespace PortalGrupoAlyne.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class EmailEnvioController : ControllerBase
    {
        private readonly DataContext _context;

        public EmailEnvioController(DataContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var dto = await _context.EmailEnvio
                .AsNoTracking()
                .Select(e => new EmailEnvioDto
                {
                    Id = e.Id,
                    UsuarioId = e.UsuarioId,
                    Email = e.Email,
                    UsuarioUsername = e.Usuario != null ? e.Usuario.Username : null,
                    UsuarioNomeCompleto = e.Usuario != null ? e.Usuario.NomeCompleto : null
                })
                .ToListAsync();

            return Ok(dto);
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(int id)
        {
            var dto = await _context.EmailEnvio
                .AsNoTracking()
                .Where(e => e.Id == id)
                .Select(e => new EmailEnvioDto
                {
                    Id = e.Id,
                    UsuarioId = e.UsuarioId,
                    Email = e.Email,
                    UsuarioUsername = e.Usuario != null ? e.Usuario.Username : null,
                    UsuarioNomeCompleto = e.Usuario != null ? e.Usuario.NomeCompleto : null
                })
                .FirstOrDefaultAsync();

            if (dto == null)
            {
                return NotFound();
            }

            return Ok(dto);
        }

        [HttpGet("usuario/{usuarioId}")]
        public async Task<IActionResult> GetByUsuarioId(int usuarioId)
        {
            var dto = await _context.EmailEnvio
                .AsNoTracking()
                .Where(e => e.UsuarioId == usuarioId)
                .Select(e => new EmailEnvioDto
                {
                    Id = e.Id,
                    UsuarioId = e.UsuarioId,
                    Email = e.Email,
                    UsuarioUsername = e.Usuario != null ? e.Usuario.Username : null,
                    UsuarioNomeCompleto = e.Usuario != null ? e.Usuario.NomeCompleto : null
                })
                .FirstOrDefaultAsync();

            if (dto == null)
            {
                return NotFound();
            }

            return Ok(dto);
        }

        [HttpPost]
        public async Task<IActionResult> CreateOrUpdate([FromBody] EmailEnvioDto model)
        {
            if (model == null)
            {
                return BadRequest("Payload inválido.");
            }

            if (model.UsuarioId <= 0)
            {
                return BadRequest("UsuarioId é obrigatório.");
            }

            if (string.IsNullOrWhiteSpace(model.Email))
            {
                return BadRequest("Email é obrigatório.");
            }

            var usuarioExiste = await _context.Usuario.AsNoTracking().AnyAsync(u => u.Id == model.UsuarioId);
            if (!usuarioExiste)
            {
                return BadRequest("Usuário não encontrado.");
            }

            var entity = await _context.EmailEnvio.FirstOrDefaultAsync(e => e.UsuarioId == model.UsuarioId);
            if (entity == null)
            {
                entity = new EmailEnvio
                {
                    UsuarioId = model.UsuarioId,
                    Email = model.Email.Trim()
                };
                _context.EmailEnvio.Add(entity);
            }
            else
            {
                entity.Email = model.Email.Trim();
                _context.EmailEnvio.Update(entity);
            }

            await _context.SaveChangesAsync();

            var dtoOut = await _context.EmailEnvio
                .AsNoTracking()
                .Where(e => e.Id == entity.Id)
                .Select(e => new EmailEnvioDto
                {
                    Id = e.Id,
                    UsuarioId = e.UsuarioId,
                    Email = e.Email,
                    UsuarioUsername = e.Usuario != null ? e.Usuario.Username : null,
                    UsuarioNomeCompleto = e.Usuario != null ? e.Usuario.NomeCompleto : null
                })
                .FirstAsync();

            return Ok(dtoOut);
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(int id, [FromBody] EmailEnvioDto model)
        {
            var entity = await _context.EmailEnvio.FirstOrDefaultAsync(e => e.Id == id);
            if (entity == null)
            {
                return NotFound();
            }

            if (model.UsuarioId <= 0)
            {
                return BadRequest("UsuarioId é obrigatório.");
            }

            if (string.IsNullOrWhiteSpace(model.Email))
            {
                return BadRequest("Email é obrigatório.");
            }

            var usuarioExiste = await _context.Usuario.AsNoTracking().AnyAsync(u => u.Id == model.UsuarioId);
            if (!usuarioExiste)
            {
                return BadRequest("Usuário não encontrado.");
            }

            var jaExisteParaUsuario = await _context.EmailEnvio.AsNoTracking()
                .AnyAsync(e => e.UsuarioId == model.UsuarioId && e.Id != id);
            if (jaExisteParaUsuario)
            {
                return BadRequest("Já existe um email cadastrado para este usuário.");
            }

            entity.UsuarioId = model.UsuarioId;
            entity.Email = model.Email.Trim();

            _context.EmailEnvio.Update(entity);
            await _context.SaveChangesAsync();

            var dtoOut = await _context.EmailEnvio
                .AsNoTracking()
                .Where(e => e.Id == entity.Id)
                .Select(e => new EmailEnvioDto
                {
                    Id = e.Id,
                    UsuarioId = e.UsuarioId,
                    Email = e.Email,
                    UsuarioUsername = e.Usuario != null ? e.Usuario.Username : null,
                    UsuarioNomeCompleto = e.Usuario != null ? e.Usuario.NomeCompleto : null
                })
                .FirstAsync();

            return Ok(dtoOut);
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            var entity = await _context.EmailEnvio.FirstOrDefaultAsync(e => e.Id == id);
            if (entity == null)
            {
                return NotFound();
            }

            _context.EmailEnvio.Remove(entity);
            await _context.SaveChangesAsync();

            return NoContent();
        }
    }
}
