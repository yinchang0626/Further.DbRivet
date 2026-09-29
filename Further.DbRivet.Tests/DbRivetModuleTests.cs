using System.Text.Json;
using Further.DbRivet.Localization;
using Further.DbRivet.Locking;
using Further.DbRivet.PostgreSql;
using Medallion.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Shouldly;
using Volo.Abp.Localization;
using Volo.Abp.Localization.ExceptionHandling;
using Volo.Abp.Modularity;
using Volo.Abp.VirtualFileSystem;
using Xunit;

namespace Further.DbRivet.Tests;

public class DbRivetModuleTests : DbRivetIntegrationTestBase
{
    [Fact]
    public void Should_Conventionally_Register_Transaction_Lock_As_Singleton()
    {
        var transactionLock = GetRequiredService<ITransactionLock>();
        transactionLock.ShouldBeOfType<PostgreSqlTransactionLock>();

        using var firstScope = ServiceProvider.CreateScope();
        using var secondScope = ServiceProvider.CreateScope();
        firstScope.ServiceProvider.GetRequiredService<ITransactionLock>()
            .ShouldBeSameAs(transactionLock);
        secondScope.ServiceProvider.GetRequiredService<ITransactionLock>()
            .ShouldBeSameAs(transactionLock);
    }

    [Fact]
    public void Should_Load_Without_Web_Database_Or_Application_Modules()
    {
        var modules = GetRequiredService<IModuleContainer>().Modules;
        modules.ShouldContain(module => module.Type == typeof(DbRivetModule));
        modules.ShouldContain(module => module.Type == typeof(DbRivetContractsModule));
        GetRequiredService<ITransactionLock>().ShouldNotBeNull();
        ServiceProvider.GetService<IDistributedLockProvider>().ShouldBeNull();

        var names = modules.Select(module => module.Type.Namespace ?? string.Empty).ToArray();
        foreach (var dependency in new[]
        {
            "Volo.Abp.AspNetCore", "Volo.Abp.EntityFrameworkCore", "Volo.Abp.Ddd",
            "Volo.Abp.Application", "Volo.Abp.Authorization",
            "Volo.Abp.Mapperly", "Volo.Abp.DistributedLocking"
        })
        {
            names.ShouldNotContain(
                name => name.StartsWith(dependency, StringComparison.Ordinal),
                $"Unexpected dependency {dependency}: {string.Join(", ", names)}");
        }

        // Localization transitively needs Validation.Abstractions, not the validation pipeline.
        modules.ShouldNotContain(module => module.Type.Name == "AbpValidationModule");
    }

    [Theory]
    [InlineData("en")]
    [InlineData("zh-Hant")]
    public async Task Should_Load_Embedded_Localization_Without_Sample_Texts(string culture)
    {
        var files = GetRequiredService<IVirtualFileProvider>();
        var file = files.GetFileInfo($"/Localization/DbRivet/{culture}.json");
        file.Exists.ShouldBeTrue();
        await using var stream = file.CreateReadStream();
        using var document = await JsonDocument.ParseAsync(stream);
        document.RootElement.GetProperty("culture").GetString().ShouldBe(culture);
        var texts = document.RootElement.GetProperty("texts");
        texts.TryGetProperty("SamplePageMessage", out _).ShouldBeFalse();
        texts.TryGetProperty("MyAccount", out _).ShouldBeFalse();

        var resource = GetRequiredService<IOptions<AbpLocalizationOptions>>()
            .Value.Resources.Get<DbRivetResource>();
        resource.DefaultCultureName.ShouldBe("en");
        resource.Contributors.Count.ShouldBe(1);
        GetRequiredService<IStringLocalizer<DbRivetResource>>().ShouldNotBeNull();
        (await resource.Contributors[0].GetSupportedCulturesAsync())
            .OrderBy(name => name, StringComparer.Ordinal)
            .ShouldBe(new[] { "en", "zh-Hant" });
    }

    [Fact]
    public void Should_Preserve_Error_Code_Localization_Mapping()
    {
        var options = GetRequiredService<IOptions<AbpExceptionLocalizationOptions>>().Value;
        options.ErrorCodeNamespaceMappings["DbRivet"].ShouldBe(typeof(DbRivetResource));
    }
}
