using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Modules.Notification;
using TailorFit.Modules.Notification.Application;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class EmailChannelSelectionTests
{
    private static IEmailChannel Resolve(Dictionary<string, string?> values)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddLogging();
        services.AddNotificationModule();
        return services.BuildServiceProvider().GetRequiredService<IEmailChannel>();
    }

    [Fact]
    public void Resend_is_used_when_its_key_is_set_even_if_smtp_is_too()
    {
        var channel = Resolve(new()
        {
            ["RESEND_API_KEY"] = "re_test",
            ["SMTP_HOST"] = "smtp.gmail.com",
            ["SMTP_FROM_EMAIL"] = "TailorFit Staging <tailorfit.staging@gmail.com>"
        });

        Assert.Equal("ResendEmailChannel", channel.GetType().Name);
        Assert.True(channel.IsConfigured);
    }

    [Fact]
    public void Smtp_is_used_when_resend_has_no_key()
    {
        var channel = Resolve(new()
        {
            ["RESEND_API_KEY"] = "",
            ["SMTP_HOST"] = "smtp.gmail.com",
            ["SMTP_FROM_EMAIL"] = "TailorFit Staging <tailorfit.staging@gmail.com>"
        });

        Assert.Equal("SmtpEmailChannel", channel.GetType().Name);
        Assert.True(channel.IsConfigured);
    }

    [Fact]
    public void Smtp_without_a_from_address_is_not_used()
    {
        var channel = Resolve(new() { ["SMTP_HOST"] = "smtp.gmail.com" });

        Assert.Equal("ResendEmailChannel", channel.GetType().Name);
        Assert.False(channel.IsConfigured);
    }

    [Fact]
    public void Email_is_off_when_neither_is_configured()
    {
        Assert.False(Resolve(new()).IsConfigured);
    }
}
