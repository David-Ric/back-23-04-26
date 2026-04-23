using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PortalGrupoAlyne.Model
{
    [Table("ia_etl_run")]
    public class IaEtlRun
    {
        [Key]
        public long Id { get; set; }
        public DateTime DataRef { get; set; }
        public DateTime StartedAt { get; set; }
        public DateTime? FinishedAt { get; set; }
        public string Status { get; set; } = "Running";
        public string TriggeredBy { get; set; } = "Schedule";
        public int? TriggeredByUserId { get; set; }
        public string? ErrorMessage { get; set; }
        public int? RowsVendas { get; set; }
        public int? RowsMetas { get; set; }
        public int? RowsParceiros { get; set; }
        public int? RowsProdutos { get; set; }
    }

    [Table("ia_dim_coordenador")]
    public class IaDimCoordenador
    {
        [Key]
        public int CoordenadorId { get; set; }
        public string Nome { get; set; } = "";
        public bool Ativo { get; set; } = true;
        public DateTime UpdatedAt { get; set; }
    }

    [Table("ia_dim_vendedor")]
    public class IaDimVendedor
    {
        [Key]
        public int VendedorId { get; set; }
        public string Nome { get; set; } = "";
        public int? CoordenadorId { get; set; }
        public bool Ativo { get; set; } = true;
        public DateTime UpdatedAt { get; set; }
    }

    [Table("ia_dim_parceiro")]
    public class IaDimParceiro
    {
        [Key]
        public int ParceiroId { get; set; }
        public string Nome { get; set; } = "";
        public string? UF { get; set; }
        public string? Cidade { get; set; }
        public string? Segmento { get; set; }
        public bool Ativo { get; set; } = true;
        public DateTime UpdatedAt { get; set; }
    }

    [Table("ia_dim_produto")]
    public class IaDimProduto
    {
        [Key]
        public int ProdutoId { get; set; }
        public string Descricao { get; set; } = "";
        public string? Grupo { get; set; }
        public string? Marca { get; set; }
        public bool Ativo { get; set; } = true;
        public DateTime UpdatedAt { get; set; }
    }

    [Table("ia_fato_vendas_dia")]
    public class IaFatoVendasDia
    {
        [Key]
        public long Id { get; set; }
        public DateTime DataRef { get; set; }
        public DateTime DataVenda { get; set; }
        public int VendedorId { get; set; }
        public int? CoordenadorId { get; set; }
        public int ParceiroId { get; set; }
        public string? UF { get; set; }
        public int ProdutoId { get; set; }
        public decimal Valor { get; set; }
        public decimal Quantidade { get; set; }
        public int Pedidos { get; set; }
    }

    [Table("ia_fato_metas_mes")]
    public class IaFatoMetasMes
    {
        [Key]
        public long Id { get; set; }
        public DateTime DataRef { get; set; }
        public string AnoMes { get; set; } = "";
        public string Nivel { get; set; } = "GERAL";
        public int? CoordenadorId { get; set; }
        public int? VendedorId { get; set; }
        public string? UF { get; set; }
        public decimal MetaValor { get; set; }
    }

    [Table("ia_chat_session")]
    public class IaChatSession
    {
        [Key]
        public long Id { get; set; }
        public int UserId { get; set; }
        public DateTime DataRef { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime LastMessageAt { get; set; }
        public string? Title { get; set; }
    }

    [Table("ia_chat_message")]
    public class IaChatMessage
    {
        [Key]
        public long Id { get; set; }
        public long SessionId { get; set; }
        public int UserId { get; set; }
        public DateTime DataRef { get; set; }
        public string Role { get; set; } = "user";
        public string Content { get; set; } = "";
        public DateTime CreatedAt { get; set; }
    }

    [Table("ia_chat_query_stats_dia")]
    public class IaChatQueryStatsDia
    {
        [Key]
        public long Id { get; set; }
        public int UserId { get; set; }
        public DateTime DataRef { get; set; }
        public string Intent { get; set; } = "CHAT";
        public string TemplateKey { get; set; } = "free_text";
        public int Count { get; set; }
        public DateTime UpdatedAt { get; set; }
    }

    [Table("ia_chat_user_preferences")]
    public class IaChatUserPreferences
    {
        [Key]
        public int UserId { get; set; }
        public string DefaultPeriodo { get; set; } = "MES_ATUAL";
        public int DefaultTopN { get; set; } = 10;
        public string DefaultScope { get; set; } = "GERAL";
        public string? DefaultUF { get; set; }
        public DateTime UpdatedAt { get; set; }
    }
}

