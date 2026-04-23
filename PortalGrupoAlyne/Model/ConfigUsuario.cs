using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PortalGrupoAlyne.Model
{
    public class ConfigUsuario
    {
        [Key]
        public int Id { get; set; }

        [ForeignKey("Usuario")]
        public int UsuarioId { get; set; }

        [StringLength(20)]
        public string? Modo { get; set; }

        public bool RecebRapido { get; set; }
    }
}

