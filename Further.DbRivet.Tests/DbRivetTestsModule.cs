using Volo.Abp;
using Volo.Abp.Modularity;

namespace Further.DbRivet.Tests;

[DependsOn(typeof(DbRivetModule), typeof(AbpTestBaseModule))]
public class DbRivetTestsModule : AbpModule
{
}
