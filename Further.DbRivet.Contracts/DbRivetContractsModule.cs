using Further.DbRivet.Localization;
using Volo.Abp.Localization;
using Volo.Abp.Localization.ExceptionHandling;
using Volo.Abp.Modularity;
using Volo.Abp.VirtualFileSystem;

namespace Further.DbRivet;

[DependsOn(typeof(AbpLocalizationModule), typeof(AbpVirtualFileSystemModule))]
public class DbRivetContractsModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<AbpVirtualFileSystemOptions>(options =>
        {
            options.FileSets.AddEmbedded<DbRivetContractsModule>();
        });

        Configure<AbpLocalizationOptions>(options =>
        {
            options.Resources
                .Add<DbRivetResource>("en")
                .AddVirtualJson("/Localization/DbRivet");
        });

        Configure<AbpExceptionLocalizationOptions>(options =>
        {
            options.MapCodeNamespace("DbRivet", typeof(DbRivetResource));
        });
    }
}
