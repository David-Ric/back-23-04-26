using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Internal;
using Microsoft.Extensions.Options;
using PortalGrupoAlyne.Model.Dtos;
using PortalGrupoAlyne.Model.Dtos.Usuarios;
using System.Security.Cryptography;
using System.Text;
using static System.Net.Mime.MediaTypeNames;

namespace PortalGrupoAlyne.Data
{
    public class DataContext : DbContext
    {
        public DataContext(DbContextOptions<DataContext> options) : base(options)
        {

        }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            base.OnConfiguring(optionsBuilder);
            //optionsBuilder
            //.UseMySql("server=localhost;database=GrupoAlyne;user=root;password=root");
        
        }
        public DbSet<RDV> Rdvs => Set<RDV>();
        public DbSet<Usuario> Usuario => Set<Usuario>();
        public DbSet<GrupoProduto> GrupoProduto { get; set; }

        public DbSet<Vendedor> Vendedor { get; set; }

        public DbSet<Produto> Produto { get; set; }

        public DbSet<Concorrente> Concorrente { get; set; }

        public DbSet<ProdutoConcorrente> ProdutoConcorrente { get; set; }

        public DbSet<Parceiro> Parceiro { get; set; }

        public DbSet<Documento> Documento { get; set; }
        public DbSet<GestaoDocumento> GestaoDocumento { get; set; }

        public DbSet<TipoNegociacao> TipoNegociacao { get; set; }

        public DbSet<TabelaPreco> TabelaPreco { get; set; }

        public DbSet<ItemTabela> ItemTabela { get; set; }
        public DbSet<Empresa> Empresa { get; set; }

        public DbSet<Pagina> Pagina { get; set; }
        public DbSet<PaginaBase> PaginaBase { get; set; }

        public DbSet<Menu> Menu { get; set; }

        public DbSet<SubMenu> SubMenu { get; set; }

        public DbSet<GrupoUsuario> GrupoUsuario { get; set; }

        public DbSet<MenuPermissao> MenuPermissao { get; set; }

        public DbSet<SubMenuPermissao> SubMenuPermissao { get; set; }

        public DbSet<PaginaPermissao> PaginaPermissao { get; set; }

        public DbSet<TabelaPrecoParceiro> TabelaPrecoParceiro { get; set; }

        public DbSet<CabecalhoPedidoVenda> CabecalhoPedidoVenda { get; set; }

        public DbSet<ItemPedidoVenda> ItemPedidoVenda { get; set; }

        public DbSet<CabecalhoOrcamento> CabecalhoOrcamento { get; set; }

        public DbSet<ItemOrcamento> ItemOrcamento { get; set; }

        public DbSet<Configuracao> Configuracao { get; set; }

        public DbSet<IntegracaoSankhya> IntegracaoSankhya { get; set; }

        public DbSet<Titulo> Titulo { get; set; }

        public DbSet<Comunicado> Comunicado { get; set; }
        public DbSet<PostLido> PostLido { get; set; }

        public DbSet<PreferenciasUsuario> PreferenciasUsuario { get; set; }

        public DbSet<ConfigUsuario> ConfigUsuario { get; set; }

        public DbSet<PermissaoRH> PermissaoRH { get; set; }

        public DbSet<ComunicadoComercial> ComunicadoComercial { get; set; }
        public DbSet<ComunicadoLido> ComunicadoLido { get; set; }
        public DbSet<Logs> Logs { get; set; }

        public DbSet<Message> Message { get; set; }

        public DbSet<Modulo> Modulo { get; set; }
        public DbSet<ColunaModulo> ColunaModulo { get; set; }

        public DbSet<OpcaoCampo> OpcaoCampo { get; set; }
        public DbSet<LigacaoTabela> LigacaoTabela { get; set; }
        public DbSet<Grafico> Grafico { get; set; }
        public DbSet<VendaxMeta> VendaxMeta { get; set; }
        public DbSet<CardDashVendedor> CardDashVendedor { get; set; }
        public DbSet<RelatorioMetaXrealizado> RelatorioMetaXrealizado { get; set; }
        public DbSet<RelatorioListaCobranca> RelatorioListaCobranca { get; set; }
        public DbSet<RelatorioVendaClientesCrescimento> RelatorioVendaClientesCrescimento { get; set; }
        public DbSet<RelatorioClienteQueda> RelatorioClienteQueda { get; set; }
        public DbSet<RelatorioVendaProdutoQueda> RelatorioVendaProdutoQueda { get; set; }
        public DbSet<RelatorioVendaProdutoCrescimento> RelatorioVendaProdutoCrescimento { get; set; }
        public DbSet<RelatorioPedidoFaturar> RelatorioPedidoFaturar { get; set; }
        public DbSet<TabelaPrecoAdicional> TabelaPrecoAdicional { get; set; }
        public DbSet<Sessao> Sessao { get; set; }
        public DbSet<LogAcao> LogAcao { get; set; }
        public DbSet<Etiqueta> Etiqueta { get; set; }
        public DbSet<EtiqParam> EtiqParam { get; set; }
        public DbSet<EmailEnvio> EmailEnvio { get; set; }

        public DbSet<IaEtlRun> IaEtlRun { get; set; }
        public DbSet<IaDimCoordenador> IaDimCoordenador { get; set; }
        public DbSet<IaDimVendedor> IaDimVendedor { get; set; }
        public DbSet<IaDimParceiro> IaDimParceiro { get; set; }
        public DbSet<IaDimProduto> IaDimProduto { get; set; }
        public DbSet<IaFatoVendasDia> IaFatoVendasDia { get; set; }
        public DbSet<IaFatoMetasMes> IaFatoMetasMes { get; set; }
        public DbSet<IaChatSession> IaChatSession { get; set; }
        public DbSet<IaChatMessage> IaChatMessage { get; set; }
        public DbSet<IaChatQueryStatsDia> IaChatQueryStatsDia { get; set; }
        public DbSet<IaChatUserPreferences> IaChatUserPreferences { get; set; }

        private byte[] CreateHash(string input, byte[] salt)
        {
            using var hmac = new HMACSHA512(salt);
            var inputBytes = Encoding.UTF8.GetBytes(input);
            var hashBytes = hmac.ComputeHash(inputBytes);
            return hashBytes;
        }

        private byte[] CreateSalt()
        {
            using var rng = new RNGCryptoServiceProvider();
            var salt = new byte[32];
            rng.GetBytes(salt);
            return salt;
        }
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {

            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<CabecalhoPedidoVenda>()
                .HasIndex(e => e.PalMPV)
                .IsUnique();

            modelBuilder.Entity<ItemPedidoVenda>()
                .HasIndex(e => new { e.PalMPV, e.ProdutoId })
                .IsUnique();

            modelBuilder.Entity<ItemPedidoVenda>()
                .Property(e => e.Inativo)
                .HasDefaultValue("N");

            modelBuilder.Entity<EmailEnvio>()
                .HasIndex(e => e.UsuarioId)
                .IsUnique();

            var password = "Sync550v";
            var salt = CreateSalt();



            modelBuilder.Entity<Usuario>().HasData(
                new Usuario
                {
                    Id = 1,
                    Email = "nfe@grupoalyne.com.br",
                    Username = "admin",
                    NomeCompleto = "Administrador Grupo Alyne",
                    PasswordHash = CreateHash(password, salt),
                    PasswordSalt = salt,
                    Status = "1",
                    GrupoId = 1,
                    Funcao = "Administrador do Sistema",
                    Telefone = "(85) 3521-8888",
                    ImagemURL = "",
                    PrimeiroLoginAdm = true
                }
            );


            modelBuilder.Entity<Empresa>().HasData(
               new Empresa
               {
                   Id = 1,
                   Descricao = "Industria"

               },
               new Empresa
               {
                   Id = 2,
                   Descricao = "Distribuidora"

               }
           );
            modelBuilder.Entity<PaginaBase>().HasData(
              new PaginaBase
              {
                  Id = 1,
                  Codigo = 1,
                  Nome = "Administrativo",
                  Url = "",
                  Icon = "fa fa-bank"
              },
              new PaginaBase
              {
                  Id = 2,
                  Codigo = 2,
                  Nome = "Trade",
                  Url = "",
                  Icon = "fa fa-bar-chart"
              },
              new PaginaBase
              {
                  Id = 3,
                  Codigo = 3,
                  Nome = "Vendas",
                  Url = "",
                  Icon = "fa fa-money"
              },
               new PaginaBase
               {
                   Id = 4,
                   Codigo = 4,
                   Nome = "Cadastros",
                   Url = "",
                   Icon = "fa fa-address-card"
               },
                new PaginaBase
                {
                    Id = 5,
                    Codigo = 5,
                    Nome = "Movimentos",
                    Url = "",
                    Icon = "fa fa-map-o"
                },
                new PaginaBase
                {
                    Id = 6,
                    Codigo = 6,
                    Nome = "Outros",
                    Url = "",
                    Icon = "fa fa-object-ungroup"
                },
                new PaginaBase
                {
                    Id = 7,
                    Codigo = 7,
                    Nome = "Consultas",
                    Url = "",
                    Icon = "fa fa-search-minus"
                },
                 new PaginaBase
                 {
                     Id = 8,
                     Codigo = 8,
                     Nome = "Relatorios",
                     Url = "",
                     Icon = "fa fa-file-o"
                 },
               new PaginaBase
               {
                   Id = 9,
                   Codigo = 9,
                   Nome = "Usuarios",
                   Url = "/cadastro-usuarios",
                   Icon = "fa fa-user-circle-o"
               },
                new PaginaBase
                {
                    Id = 10,
                    Codigo = 10,
                    Nome = "Grupo de Usuarios",
                    Url = "/cadastro-grupo-usuarios",
                    Icon = "fa fa-users"
                },
                 new PaginaBase
                 {
                     Id = 11,
                     Codigo = 11,
                     Nome = "Produtos",
                     Url = "/cadastro-produtos",
                     Icon = "fa fa-cart-plus"
                 },
                 new PaginaBase
                 {
                     Id = 12,
                     Codigo = 12,
                     Nome = "Grupo de Produtos",
                     Url = "/cadastro-grupos-produtos",
                     Icon = "fa fa-shopping-bag"
                 },
                 new PaginaBase
                 {
                     Id = 13,
                     Codigo = 13,
                     Nome = "Vendedores",
                     Url = "/cadastro-vendedores",
                     Icon = "fa fa-user-plus"
                 },
               new PaginaBase
               {
                   Id = 14,
                   Codigo = 14,
                   Nome = "Parceiros",
                   Url = "/cadastro-parceiros",
                   Icon = "fa fa-users"
               },
                 new PaginaBase
                 {
                     Id = 15,
                     Codigo = 15,
                     Nome = "Empresas",
                     Url = "/cadastro-tipo-empresa",
                     Icon = "fa fa-briefcase"
                 },
                 new PaginaBase
                 {
                     Id = 16,
                     Codigo = 16,
                     Nome = "Concorrentes",
                     Url = "/cadastro-concorrentes",
                     Icon = "fa fa-user-times"
                 },
                 new PaginaBase
                 {
                     Id = 17,
                     Codigo = 17,
                     Nome = "Produto x Concorrente",
                     Url = "/produtos-concorrentes",
                     Icon = "fa fa-user-times"
                 },
                 new PaginaBase
                 {
                     Id = 18,
                     Codigo = 18,
                     Nome = "Tipo de Negociação",
                     Url = "/cadastro-tipo-negociacao",
                     Icon = "fa fa-credit-card"
                 },
                 new PaginaBase
                 {
                     Id = 19,
                     Codigo = 19,
                     Nome = "Tabela de Preço",
                     Url = "/tabela-de-preco",
                     Icon = "fa fa-calculator"
                 },

                 new PaginaBase
                 {
                     Id = 21,
                     Codigo = 21,
                     Nome = "Cadastro de Páginas",
                     Url = "/cadastro-de-paginas",
                     Icon = "fa fa-id-card-o"
                 },
                  new PaginaBase
                  {
                      Id = 22,
                      Codigo = 22,
                      Nome = "Montar Menu",
                      Url = "/montar-menu",
                      Icon = "fa fa-newspaper-o"
                  },
                  new PaginaBase
                  {
                      Id = 23,
                      Codigo = 23,
                      Nome = "Pedido de Vendas",
                      Url = "/pedido_vendas",
                      Icon = "fa fa-line-chart"

                  },
                   new PaginaBase
                   {
                       Id = 24,
                       Codigo = 24,
                       Nome = "Receber dados Sankhya",
                       Url = "",
                       Icon = "fa fa-external-link-square"

                   }

          );

            modelBuilder.Entity<Menu>().HasData(
              new Menu
              {
                  Id = 1,
                  Codigo = 1,
                  Ordem = 0,
                  Nome = "Administrativo",
                  Icon = "fa fa-bank",

              },
               new Menu
               {
                   Id = 2,
                   Codigo = 4,
                   Ordem = 0,
                   Nome = "Cadastros",
                   Icon = "fa fa-address-card",

               },
               new Menu
               {
                   Id = 3,
                   Codigo = 5,
                   Ordem = 0,
                   Nome = "Movimentos",
                   Icon = "fa fa-map-o",

               },
               new Menu
               {
                   Id = 4,
                   Codigo = 7,
                   Ordem = 0,
                   Nome = "Consultas",
                   Icon = "fa fa-search-minus",

               },
                new Menu
                {
                    Id = 5,
                    Codigo = 6,
                    Ordem = 0,
                    Nome = "Outros",
                    Icon = "fa fa-object-ungroup",

                },
                new Menu
                {
                    Id = 10,
                    Codigo = 25,
                    Ordem = 0,
                    Nome = "Configurações",
                    Icon = "fa fa-cogs"
                }
          );

            modelBuilder.Entity<SubMenu>().HasData(
             new SubMenu
             {
                 Id = 1,
                 Codigo = 4,
                 Ordem = 0,
                 Nome = "Cadastros",
                 Icon = "fa fa-address-card",
                 MenuId = 1
             },
              new SubMenu
              {
                  Id = 2,
                  Codigo = 5,
                  Ordem = 0,
                  Nome = "Movimentos",
                  Icon = "fa fa-map-o",
                  MenuId = 1
              },
               new SubMenu
               {
                   Id = 3,
                   Codigo = 7,
                   Ordem = 0,
                   Nome = "Consultas",
                   Icon = "fa fa-search-minus",
                   MenuId = 1
               },
               new SubMenu
               {
                   Id = 4,
                   Codigo = 6,
                   Ordem = 0,
                   Nome = "Outros",
                   Icon = "fa fa-object-ungroup",
                   MenuId = 1
               },
               new SubMenu
               {
                   Id = 10,
                   Codigo = 25,
                   Ordem = 0,
                   Nome = "Configurações",
                   Icon = "fa fa-cogs",
                   MenuId = 1
               }
         );
            modelBuilder.Entity<Pagina>().HasData(
                 new Pagina
                 {
                     Id = 1,
                     Codigo = 13,
                     Nome = "Empresas",
                     Url = "/cadastro-tipo-empresa",
                     Icon = "fa fa-briefcase",
                     MenuId = 1,
                     SubMenuId = 1,


                 },
                  new Pagina
                  {
                      Id = 2,
                      Codigo = 13,
                      Nome = "Vendedores",
                      Url = "/cadastro-vendedores",
                      Icon = "fa fa-user-plus",
                      MenuId = 1,
                      SubMenuId = 1,

                  }, new Pagina
                  {
                      Id = 3,
                      Codigo = 18,
                      Nome = "Tipo de Negociação",
                      Url = "/cadastro-tipo-negociacao",
                      Icon = "fa fa-credit-card",
                      MenuId = 1,
                      SubMenuId = 1,
                  },
                  new Pagina
                  {
                      Id = 4,
                      Codigo = 14,
                      Nome = "Parceiros",
                      Url = "/cadastro-parceiros",
                      Icon = "fa fa-users",
                      MenuId = 1,
                      SubMenuId = 1,
                  },
                  new Pagina
                  {
                      Id = 5,
                      Codigo = 12,
                      Nome = "Grupo de Produtos",
                      Url = "/cadastro-grupos-produtos",
                      Icon = "fa fa-shopping-bag",
                      MenuId = 1,
                      SubMenuId = 1,
                  },
                  new Pagina
                  {
                      Id = 6,
                      Codigo = 11,
                      Nome = "Produtos",
                      Url = "/cadastro-produtos",
                      Icon = "fa fa-cart-plus",
                      MenuId = 1,
                      SubMenuId = 1,
                  },
                  new Pagina
                  {
                      Id = 7,
                      Codigo = 16,
                      Nome = "Concorrentes",
                      Url = "/cadastro-concorrentes",
                      Icon = "fa fa-user-times",
                      MenuId = 1,
                      SubMenuId = 1,
                  },
                  new Pagina
                  {
                      Id = 8,
                      Codigo = 17,
                      Nome = "Produto x Concorrente",
                      Url = "/produtos-concorrentes",
                      Icon = "fa fa-user-times",
                      MenuId = 1,
                      SubMenuId = 1,
                  },
                  new Pagina
                  {
                      Id = 9,
                      Codigo = 19,
                      Nome = "Tabela de Preço",
                      Url = "/tabela-de-preco",
                      Icon = "fa fa-calculator",
                      MenuId = 1,
                      SubMenuId = 1,
                  },

                  new Pagina
                  {
                      Id = 11,
                      Codigo = 23,
                      Nome = "Pedido de Vendas",
                      Url = "/pedido_vendas",
                      Icon = "fa fa-line-chart",
                      MenuId = 1,
                      SubMenuId = 2,
                  },
              new Pagina
              {
                  Id = 12,
                  Codigo = 9,
                  Nome = "Usuarios",
                  Url = "/cadastro-usuarios",
                  Icon = "fa fa-user-circle-o",
                  MenuId = 1,
                  SubMenuId = 4,
              },
               new Pagina
               {
                   Id = 13,
                   Codigo = 10,
                   Nome = "Grupo de Usuarios",
                   Url = "/cadastro-grupo-usuarios",
                   Icon = "fa fa-users",
                   MenuId = 1,
                   SubMenuId = 4,
               },

                  new Pagina
                  {
                      Id = 16,
                      Codigo = 24,
                      Nome = "Receber dados Sankhya",
                      Url = "",
                      Icon = "fa fa-external-link-square",
                      MenuId = 1,
                      SubMenuId = 4,

                  },

                    new Pagina
                    {
                        Id = 29,
                        Codigo = 26,
                        Nome = "Restaurar dados sistema",
                        Url = "",
                        Icon = "fa fa-refresh",
                        MenuId = 1,
                        SubMenuId = 10,
                    },
                  new Pagina
                  {
                      Id = 17,
                      Codigo = 13,
                      Nome = "Empresas",
                      Url = "/cadastro-tipo-empresa",
                      Icon = "fa fa-briefcase",
                      MenuId = 2,


                  },
                  new Pagina
                  {
                      Id = 18,
                      Codigo = 13,
                      Nome = "Vendedores",
                      Url = "/cadastro-vendedores",
                      Icon = "fa fa-user-plus",
                      MenuId = 2,


                  }, new Pagina
                  {
                      Id = 19,
                      Codigo = 18,
                      Nome = "Tipo de Negociação",
                      Url = "/cadastro-tipo-negociacao",
                      Icon = "fa fa-credit-card",
                      MenuId = 2,

                  },
                  new Pagina
                  {
                      Id = 20,
                      Codigo = 14,
                      Nome = "Parceiros",
                      Url = "/cadastro-parceiros",
                      Icon = "fa fa-users",
                      MenuId = 2,
                  },
                  new Pagina
                  {
                      Id = 21,
                      Codigo = 12,
                      Nome = "Grupo de Produtos",
                      Url = "/cadastro-grupos-produtos",
                      Icon = "fa fa-shopping-bag",
                      MenuId = 2,
                  },
                  new Pagina
                  {
                      Id = 22,
                      Codigo = 11,
                      Nome = "Produtos",
                      Url = "/cadastro-produtos",
                      Icon = "fa fa-cart-plus",
                      MenuId = 2,
                  },
                  new Pagina
                  {
                      Id = 23,
                      Codigo = 16,
                      Nome = "Concorrentes",
                      Url = "/cadastro-concorrentes",
                      Icon = "fa fa-user-times",
                      MenuId = 2,

                  },
                  new Pagina
                  {
                      Id = 24,
                      Codigo = 17,
                      Nome = "Produto x Concorrente",
                      Url = "/produtos-concorrentes",
                      Icon = "fa fa-user-times",
                      MenuId = 2,
                  },
                  new Pagina
                  {
                      Id = 25,
                      Codigo = 19,
                      Nome = "Tabela de Preço",
                      Url = "/tabela-de-preco",
                      Icon = "fa fa-calculator",
                      MenuId = 2,
                  },

                  new Pagina
                  {
                      Id = 26,
                      Codigo = 23,
                      Nome = "Pedido de Vendas",
                      Url = "/pedido_vendas",
                      Icon = "fa fa-line-chart",
                      MenuId = 3,

                  },
              new Pagina
              {
                  Id = 27,
                  Codigo = 9,
                  Nome = "Usuarios",
                  Url = "/cadastro-usuarios",
                  Icon = "fa fa-user-circle-o",
                  MenuId = 5,

              },
               new Pagina
               {
                   Id = 28,
                   Codigo = 10,
                   Nome = "Grupo de Usuarios",
                   Url = "/cadastro-grupo-usuarios",
                   Icon = "fa fa-users",
                   MenuId = 5,

               },

                  new Pagina
                  {
                      Id = 31,
                      Codigo = 24,
                      Nome = "Receber dados Sankhya",
                      Url = "",
                      Icon = "fa fa-external-link-square",
                      MenuId = 5,


                  },
                  new Pagina
                  {
                      Id = 32,
                      Codigo = 26,
                      Nome = "Restaurar dados sistema",
                      Url = "",
                      Icon = "fa fa-refresh",
                      MenuId = 10,


                  },
                   new Pagina
                   {
                       Id = 33,
                       Codigo = 27,
                       Nome = "Dashboard",
                       Url = "/dashboard",
                       Icon = "fa fa-line-chart",
                       MenuId = 4,
                   },
                   new Pagina
                   {
                       Id = 34,
                       Codigo = 27,
                       Nome = "Dashboard",
                       Url = "/dashboard",
                       Icon = "fa fa-line-chart",
                       MenuId = 1,
                       SubMenuId = 3,
                   },
                   new Pagina
                   {
                       Id = 35,
                       Codigo = 28,
                       Nome = "Configurações Avançadas",
                       Url = "/configuracoes",
                       Icon = "fa fa-cogs",
                       MenuId = 1,
                       SubMenuId = 10,
                   }
                   ,
                   new Pagina
                   {
                       Id = 36,
                       Codigo = 28,
                       Nome = "Configurações Avançadas",
                       Url = "/configuracoes",
                       Icon = "fa fa-cogs",
                       MenuId = 10,

                   },
                    new Pagina
                    {
                        Id = 37,
                        Codigo = 29,
                        Nome = "Relatório Vendedor",
                        Url = "/relatorio-vendedor",
                        Icon = "fa fa-file-word-o",
                        MenuId = 1,
                        SubMenuId = 3,
                    }, new Pagina
                    {
                        Id = 38,
                        Codigo = 29,
                        Nome = "Relatório Vendedor",
                        Url = "/relatorio-vendedor",
                        Icon = "fa fa-file-word-o",
                        MenuId = 4,

                    },
                    new Pagina
                    {
                        Id = 39,
                        Codigo = 30,
                        Nome = "Acompanhamento de Pedidos",
                        Url = "/acompanhamento-de-pedidos",
                        Icon = "fa fa-file-o",
                        MenuId = 1,
                        SubMenuId = 3,
                    }, new Pagina
                    {
                        Id = 40,
                        Codigo = 30,
                        Nome = "Acompanhamento de Pedidos",
                        Url = "/acompanhamento-de-pedidos",
                        Icon = "fa fa-file-o",
                        MenuId = 4,

                    },
                        new Pagina
                        {
                            Id = 41,
                            Codigo = 31,
                            Nome = "CI - RH",
                            Url = "/comunicacao-interna",
                            Icon = "fa fa-comments-o",
                            MenuId = 1,
                            SubMenuId = 4,
                        }, new Pagina
                        {
                            Id = 42,
                            Codigo = 31,
                            Nome = "CI - RH",
                            Url = "/comunicacao-interna",
                            Icon = "fa fa-comments-o",
                            MenuId = 5,

                        },
                     new Pagina
                     {
                         Id = 43,
                         Codigo = 32,
                         Nome = "Espaço Colaborador",
                         Url = "/espaco-colaborador",
                         Icon = "fa fa-comments-o",
                         MenuId = 1,
                         SubMenuId = 4,
                     }, new Pagina
                     {
                         Id = 44,
                         Codigo = 32,
                         Nome = "Espaço Colaborador",
                         Url = "/espaco-colaborador",
                         Icon = "fa fa-comments-o",
                         MenuId = 5,

                     },
                     new Pagina
                     {
                         Id = 45,
                         Codigo = 33,
                         Nome = "CI - Comercial",
                         Url = "/comunicacao-interna-comercial",
                         Icon = "fa fa-commenting",
                         MenuId = 1,
                         SubMenuId = 4,
                     }, new Pagina
                     {
                         Id = 46,
                         Codigo = 33,
                         Nome = "CI - Comercial",
                         Url = "/comunicacao-interna-comercial",
                         Icon = "fa fa-commenting",
                         MenuId = 5,

                     },
                     new Pagina
                     {
                         Id = 47,
                         Codigo = 34,
                         Nome = "Comissões",
                         Url = "/comissoes",
                         Icon = "fa fa-money",
                         MenuId = 1,
                         SubMenuId = 3,
                     }, new Pagina
                     {
                         Id = 48,
                         Codigo = 34,
                         Nome = "Comissões",
                         Url = "/comissoes",
                         Icon = "fa fa-money",
                         MenuId = 4,

                     }, new Pagina
                     {
                         Id = 200,
                         Codigo = 37,
                         Nome = "Acompanhamento Vendas",
                         Url = "/acompanhamento-vendas",
                         Icon = "fa fa-money",
                         MenuId = 4,

                     },
                     new Pagina
                     {
                         Id = 201,
                         Codigo = 38,
                         Nome = "Sessões em uso",
                         Url = "/sessoes-em-uso",
                         Icon = "",
                         MenuId = 1,
                         SubMenuId = 4,
                     },
                     new Pagina
                     {
                         Id = 202,
                         Codigo = 39,
                         Nome = "Log Ações",
                         Url = "/log-acoes",
                         Icon = "",
                         MenuId = 1,
                         SubMenuId = 4,
                     },
                     new Pagina
                     {
                         Id = 203,
                         Codigo = 40,
                         Nome = "Etiquetas",
                         Url = "/etiquetas",
                         Icon = "",
                         MenuId = 1,
                         SubMenuId = 4,
                     }, new Pagina
                     {
                         Id = 204,
                         Codigo = 40,
                         Nome = "Etiquetas",
                         Url = "/etiquetas",
                         Icon = "",
                         MenuId = 5,

                     }, new Pagina
                     {
                         Id = 205,
                         Codigo = 42,
                         Nome = "Pedidos em Processo",
                         Url = "/pedidos-em-processamento",
                         Icon = "fa fa-line-chart",
                         MenuId = 1,
                         SubMenuId = 2,
                     }, new Pagina
                     {
                         Id = 206,
                         Codigo = 42,
                         Nome = "Pedidos em Processo",
                         Url = "/pedidos-em-processamento",
                         Icon = "fa fa-line-chart",
                         MenuId = 3,
                         
                     }, new Pagina
                     {
                         Id = 207,
                         Codigo = 43,
                         Nome = "Orçamento",
                         Url = "/orcamento",
                         Icon = "fa fa-file-text-o",
                         MenuId = 1,
                         SubMenuId = 2,
                     }, new Pagina
                     {
                         Id = 208,
                         Codigo = 44,
                         Nome = "Emails Envio Pedidos",
                         Url = "/emails-envio-pedidos",
                         Icon = "fa fa-envelope",
                         MenuId = 1,
                         SubMenuId = 1,
                     }


          );
            modelBuilder.Entity<MenuPermissao>().HasData(
              new MenuPermissao
              {
                  Id = 200,
                  GrupoUsuarioId = 5,
                  Codigo = 7,
                  Nome = "Consultas"

              });
            modelBuilder.Entity<PaginaPermissao>().HasData(
              new PaginaPermissao
              {
                  Id = 200,
                  Codigo = 37,
                  Nome = "Acompanhamento Vendas",
                  MenuPermissaoId = 200,
                  GrupoUsuarioId = 5

              });
            modelBuilder.Entity<GrupoUsuario>().HasData(
               new GrupoUsuario
               {
                   Id = 1,
                   Nome = "Administrativo"

               },
                new GrupoUsuario
                {
                    Id = 2,
                    Nome = "Representante"

                }, new GrupoUsuario
                {
                    Id = 5,
                    Nome = "Coordenador"

                }
           );

            modelBuilder.Entity<Configuracao>().HasData(
                 new Configuracao
                 {
                     Id = 1,
                     SankhyaServidor = "http://10.0.0.254:8280/",
                     SankhyaUsuario = "ADMIN",
                     SankhyaSenha = "SYNC550V",
                     Envio = 0
                 }
             );
            modelBuilder.Entity<IntegracaoSankhya>().HasData(
               new IntegracaoSankhya
               {
                   Id = 1,
                   TabelaPortal = "Vendedor",
                   ChaveTabelaPortal = "Id",
                   SqlObterSankhya = @"SELECT CODVEND Id, APELIDO Nome, ATIVO Status, ISNULL(EMAIL, '') Email, 
                    TIPVEND Tipo, CASE WHEN ATUACOMPRADOR = 'S' THEN 1 ELSE 0 END AtuaCompras, DTALTER AtualizadoEm
                    FROM TGFVEN VEN WHERE VEN.CODVEND = $VendedorId "
               },
                     new IntegracaoSankhya
                     {
                         Id = 2,
                         TabelaPortal = "TipoNegociacao",
                         ChaveTabelaPortal = "Id",
                         SqlObterSankhya = @"SELECT CPL.SUGTIPNEGSAID Id
                        , RTRIM(LTRIM(TPV.DESCRTIPVENDA)) Descricao
                        , TPV.DHALTER AtualizadoEm
					FROM TGFCPL CPL
					JOIN TGFTPV TPV ON TPV.CODTIPVENDA = CPL.SUGTIPNEGSAID
					JOIN TGFPAR PAR ON PAR.CODPARC = CPL.CODPARC
					WHERE PAR.CODVEND = $VendedorId
						AND PAR.ATIVO = 'S'
						AND PAR.CLIENTE = 'S'
					GROUP BY CPL.SUGTIPNEGSAID 
						, RTRIM(LTRIM(TPV.DESCRTIPVENDA))
						, TPV.DHALTER"
                     },
                    new IntegracaoSankhya
                    {
                        Id = 3,
                        TabelaPortal = "Parceiro",
                        ChaveTabelaPortal = "Id",
                        SqlObterSankhya = @"SELECT PAR.CODPARC AS Id,
    REPLACE(PAR.RAZAOSOCIAL, CHAR(39),'') AS Nome,
    PAR.TIPPESSOA AS TipoPessoa,
    REPLACE(PAR.NOMEPARC, CHAR(39),'') AS NomeFantasia,
    PAR.CGC_CPF AS Cnpj_Cpf,
    ISNULL(PAR.EMAIL, '') AS Email,
    ISNULL(PAR.TELEFONE, '') AS Fone,
    PAR.CODTIPPARC AS Canal,
    REPLACE(ISNULL(EN1.TIPO +' '+ EN1.NOMEEND, ''), CHAR(39), '') AS Endereco,
    REPLACE(ISNULL(BAI.NOMEBAI, ''), CHAR(39), '') AS Bairro,
    REPLACE(CID.NOMECID, CHAR(39), '') AS Municipio,
    UFS.UF AS UF,
    PAR.ATIVO AS Status,
    ISNULL(CPL.SUGTIPNEGSAID, 0) AS TipoNegociacao,
    PAR.CODVEND AS VendedorId,
    PAR.DTALTER AS AtualizadoEm,
    ISNULL(PAR.LIMCRED,0) as LC,
    ISNULL(PAR.LIMCRED, 0) - ISNULL(PED.VLRPED, 0) - ISNULL(FIN.VLRTIT, 0) AS SC
FROM 
    TGFPAR (NOLOCK) PAR
    JOIN TGFVEN (NOLOCK) VEN ON VEN.CODVEND = PAR.CODVEND AND VEN.CODVEND =  $VendedorId
    JOIN TSICID (NOLOCK) CID ON CID.CODCID = PAR.CODCID
    JOIN TSIUFS (NOLOCK) UFS ON UFS.CODUF = CID.UF
    LEFT JOIN TGFCPL (NOLOCK) CPL ON CPL.CODPARC = PAR.CODPARC
    LEFT JOIN TSIEND (NOLOCK) EN1 ON EN1.CODEND = PAR.CODEND
    LEFT JOIN TSIBAI (NOLOCK) BAI ON BAI.CODBAI = PAR.CODBAI
    LEFT JOIN (
        SELECT 
            CAB.CODPARC,
            SUM(((ITE.QTDNEG-ITE.QTDENTREGUE) * VLRUNIT)) AS VLRPED
        FROM 
            TGFITE ITE 
            JOIN TGFCAB CAB ON CAB.NUNOTA = ITE.NUNOTA
        WHERE 
            (ITE.QTDNEG-ITE.QTDENTREGUE) > 0
            AND ITE.PENDENTE = 'S'
        GROUP BY 
            CAB.CODPARC
    ) PED ON PED.CODPARC = PAR.CODPARC
    LEFT JOIN (
        SELECT 
            CAB.CODPARC,
            SUM(FIN.VLRDESDOB-FIN.VLRDESC-FIN.VLRBAIXA) AS VLRTIT
        FROM 
            TGFCAB CAB
            JOIN TGFFIN FIN ON FIN.NUNOTA = CAB.NUNOTA
        WHERE 
            CAB.TIPMOV = 'V'
            AND FIN.VLRDESDOB-FIN.VLRDESC-FIN.VLRBAIXA > 0
            AND FIN.PROVISAO <> 'S'
            AND ISNULL(FIN.NURENEG, 0) = 0
        GROUP BY 
            CAB.CODPARC
    ) FIN ON FIN.CODPARC = PAR.CODPARC
WHERE 
    PAR.CODPARC > 0
    AND PAR.CODVEND > 0
    AND PAR.CLIENTE = 'S'
    AND PAR.CODVEND =  $VendedorId"
                    },
                    new IntegracaoSankhya
                    {
                        Id = 4,
                        TabelaPortal = "GrupoProduto",
                        ChaveTabelaPortal = "Id",
                        SqlObterSankhya = @"SELECT convert(int,SUBSTRING(RTRIM(CODGRUPOPROD),2,5)) Id, 
                    RTRIM(LTRIM(REPLACE(ISNULL(DESCRGRUPOPROD,''), CHAR(39),''))) Nome
                    FROM sankhya.TGFGRU (NOLOCK)
                    WHERE ANALITICO = 'S'
                    and SUBSTRING(RTRIM(CODGRUPOPROD),1,3) = '120'"
                    },
                    new IntegracaoSankhya
                    {
                        Id = 5,
                        TabelaPortal = "Produto",
                        ChaveTabelaPortal = "Id",
                        SqlObterSankhya = @"SELECT PRO.CODPROD Id, 
                        substring(PRO.DESCRPROD,1,60) as Nome,  
                        convert(int,SUBSTRING(RTRIM(CODGRUPOPROD),2,5)) GrupoProdutoId,
                        PRO.DTALTER AtualizadoEm,
                        PRO.CODVOL TipoUnid,
                        ISNULL(VOA.CODVOL,'UN') TipoUnid2,
                        ISNULL(VOA.QUANTIDADE,1) Conv,
                        isnull(IPI.PERCENTUAL,0) as AliIpi,
                        ISNULL(PRO.ATIVO,'S') Ativo
                    FROM sankhya.TGFPRO (NOLOCK) PRO
                    LEFT JOIN sankhya.TGFVOA (NOLOCK) VOA ON VOA.CODPROD = PRO.CODPROD AND VOA.ATIVO = 'S' AND VOA.AD_UNCOM = 'S'
                    LEFT JOIN sankhya.TGFIPI (NOLOCK) IPI ON IPI.CODIPI = PRO.CODIPI AND VOA.ATIVO = 'S'
                    WHERE PRO.CODPROD <> 0 AND PRO.USOPROD IN ('V','R')"
                    },

                     new IntegracaoSankhya
                     {
                         Id = 6,
                         TabelaPortal = "TabelaPreco",
                         ChaveTabelaPortal = "Id",
                       SqlObterSankhya = @"SELECT NTA.CODTAB Id, 1 Codigo, RTRIM(LTRIM(NTA.NOMETAB)) Descricao, MAX(ISNULL(NTA.ATIVO, 'N')) Ativo, TAB.DTVIGOR DataInicial, '2070-01-01 01:01:01' DataFinal 
                    FROM TGFNTA (NOLOCK) NTA
                    JOIN (SELECT CODTAB, MAX(DTVIGOR) DTVIGOR FROM TGFTAB (NOLOCK) GROUP BY CODTAB) TAB ON TAB.CODTAB = NTA.CODTAB
                    JOIN TGFPAEM (NOLOCK) PAEM ON PAEM.CODTAB = NTA.CODTAB
                                            AND PAEM.CODEMP IN (1,2,3)
                    JOIN TGFPAR (NOLOCK) PAR ON PAR.CODPARC = PAEM.CODPARC
                    JOIN TGFVEN (NOLOCK) VEN ON VEN.CODVEND = PAR.CODVEND 
                                            AND VEN.CODVEND = $VendedorId 
                    GROUP BY NTA.CODTAB,TAB.CODTAB,RTRIM(LTRIM(NTA.NOMETAB)),TAB.DTVIGOR 
                    ORDER BY 1"
                     },
                      new IntegracaoSankhya
                      {
                          Id = 7,
                          TabelaPortal = "ItemTabela",
                          ChaveTabelaPortal = "TabelaPrecoId,IdProd",
                          SqlObterSankhya = @"SELECT TAB.CODTAB TabelaPrecoId, EXC.CODPROD IdProd, EXC.VLRVENDA Preco, 
                    ISNULL(EXC.AD_DTALTER, '1970-01-01 01:01:02') AtualizadoEm
                    FROM TGFTAB TAB
                    JOIN TGFNTA NTA ON NTA.CODTAB = TAB.CODTAB
                    JOIN TGFEXC EXC ON EXC.NUTAB = TAB.NUTAB
                    JOIN TGFPRO PRO ON PRO.CODPROD = EXC.CODPROD
                    WHERE TAB.CODTAB IN (	SELECT NTA.CODTAB 
                                            FROM TGFNTA (NOLOCK) NTA
                                            JOIN TGFPAEM (NOLOCK) PAEM ON PAEM.CODTAB = NTA.CODTAB
                                            JOIN TGFPAR (NOLOCK) PAR ON PAR.CODPARC = PAEM.CODPARC
						                    JOIN TGFVEN (NOLOCK) VEN ON VEN.CODVEND = PAR.CODVEND 
                                                                    AND VEN.CODVEND = $VendedorId  
                                            GROUP BY NTA.CODTAB,RTRIM(LTRIM(NTA.NOMETAB)))
                    AND EXC.NUTAB = (SELECT TOP 1 NUTAB FROM TGFTAB WHERE CODTAB = TAB.CODTAB
                                    AND CONVERT(DATE,DTVIGOR) <= CONVERT(DATE,GETDATE())
                                    ORDER BY EXC.CODPROD, DTVIGOR DESC)
                    --AND ISNULL(EXC.AD_DTALTER, '1970-01-01 01:01:02') > '$AtualizadoEm'
                    ORDER BY TAB.CODTAB, PRO.CODPROD"
                      },
                       new IntegracaoSankhya
                       {
                           Id = 8,
                           TabelaPortal = "TabelaPrecoParceiro",
                           ChaveTabelaPortal = "ParceiroId,EmpresaId,TabelaPrecoId",
                          SqlObterSankhya = @"SELECT PAR.CODPARC ParceiroId, PAEM.CODEMP EmpresaId, PAEM.CODTAB TabelaPrecoId
                     FROM TGFPAR (NOLOCK) PAR
                     JOIN TGFPAEM (NOLOCK) PAEM ON PAEM.CODPARC = PAR.CODPARC
                     JOIN TGFNTA (NOLOCK) NTA ON NTA.CODTAB = PAEM.CODTAB
                     JOIN TGFVEN (NOLOCK) VEN ON VEN.CODVEND = PAR.CODVEND
                                             AND VEN.CODVEND = $VendedorId 
                     WHERE PAR.CLIENTE = 'S' 
                     AND PAR.CODPARC > 0 
                     AND PAR.CODVEND > 0
                     AND PAR.ATIVO = 'S'
                     AND ISNULL(NTA.ATIVO, 'N') = 'S'"
                       },
                        new IntegracaoSankhya
                        {
                            Id = 9,
                            TabelaPortal = "Titulo",
                            ChaveTabelaPortal = "EmpresaId,ParceiroId,NuUnico",
                            SqlObterSankhya = @"SELECT FIN.CODEMP as EmpresaId
	                , FIN.CODPARC as ParceiroId
	                , FIN.NUNOTA as NuUnico
	                , FIN.DESDOBRAMENTO as Parcela
	                , CONVERT(DATE,FIN.DTNEG) as DataEmissao
	                , CONVERT(DATE,FIN.DTVENC) as DataVencim
	                , FIN.VLRDESDOB as Valor
	
	                FROM TGFFIN FIN 
	                JOIN TGFCAB CAB ON CAB.NUNOTA = FIN.NUNOTA
                        JOIN TGFPAR PAR ON FIN.CODPARC = PAR.CODPARC
	                WHERE (VLRDESDOB-(VLRBAIXA+VLRDESC)) > 0
                                AND PAR.ATIVO = 'S'
		                AND PROVISAO = 'N'
		                AND FIN.RECDESP = 1
		                AND FIN.DHBAIXA IS NULL
		                AND FIN.CODTIPTIT IN (0,4)
		                AND FIN.CODTIPOPER NOT IN (1020,5016,5019,5029)
		                AND CONVERT(DATE,FIN.DTVENC) < convert(date,dateadd(day, -3, getdate()))
		                AND FIN.CODVEND = $VendedorId 
		                AND FIN.CODPARC NOT IN (471,512,589,1293)"
                        },
                        new IntegracaoSankhya
                        {
                            Id = 10,
                            TabelaPortal = "TabelaPrecoAdicional",
                            ChaveTabelaPortal = "EmpresaId,ParceiroId,IdProd",
                            SqlObterSankhya = @"Select AD.CODEMP as EmpresaId 
	                 , AD.CODPARC as ParceiroId 
	                 , EXC.CODPROD as IdProd
	                 , EXC.VLRVENDA as Preco
	 
	                 FROM AD_TABCLI AD 
	                 JOIN TGFPAR PAR ON PAR.CODPARC = AD.CODPARC 
	                 JOIN TGFEXC EXC ON EXC.NUTAB = AD.CODTAB 
	                 WHERE PAR.CODVEND = $VendedorId"
                        }

           );

        }


    }
}
