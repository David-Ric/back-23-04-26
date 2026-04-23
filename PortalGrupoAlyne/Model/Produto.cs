using PortalGrupoAlyne.Model.Dtos;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PortalGrupoAlyne.Model
{
   
    public class Produto 
    {
        [Key]
        public int Id { get; set; }

        [StringLength(60, ErrorMessage = "inserir no máximo 60 caracteres")]
        public string? Nome { get; set; }
        [StringLength(4, ErrorMessage = "inserir no máximo 4 caracteres")]
        public string? TipoUnid { get; set; }
        [StringLength(4, ErrorMessage = "inserir no máximo 4 caracteres")]
        public string? TipoUnid2 { get; set; }
        public int? Conv { get; set; }
        public float? AliIpi { get; set; }
        [StringLength(1, ErrorMessage = "inserir no máximo 1 caractere")]
        public string? Ativo { get; set; }

        [ForeignKey("GrupoProduto")]
        public int GrupoProdutoId { get; set; }
        public GrupoProduto? GrupoProduto  { get; set; }
        public DateTime? AtualizadoEm { get; set; }
    }
}
