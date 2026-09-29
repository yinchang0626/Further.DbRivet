using Volo.Abp.Modularity;

namespace Further.DbRivet;

[DependsOn(typeof(DbRivetContractsModule))]
public class DbRivetModule : AbpModule
{
}
