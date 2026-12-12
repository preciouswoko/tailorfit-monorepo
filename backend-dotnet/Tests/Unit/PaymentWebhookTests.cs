using Microsoft.Extensions.Logging.Abstractions;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Payments.Application;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class PaymentWebhookTests
{
    private sealed class Provider(bool configured, bool validSignature) : IPaymentProvider
    {
        public bool ReadCalled;
        public string Name => "test";
        public bool IsConfigured => configured;
        public Task<ProviderCheckout?> StartCheckoutAsync(ProviderCheckoutRequest request, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ProviderTransaction?> VerifyAsync(string reference, CancellationToken ct = default) => throw new NotSupportedException();
        public bool IsValidWebhook(ReadOnlySpan<byte> rawBody, string? signature) => validSignature;
        public Task<ProviderRefundResult> RefundAsync(ProviderRefundRequest request, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ProviderRefundResult> GetRefundAsync(string providerRefundId, CancellationToken ct = default) => throw new NotSupportedException();

        public ProviderWebhookEvent? ReadWebhook(ReadOnlySpan<byte> rawBody)
        {
            ReadCalled = true;
            return new ProviderWebhookEvent("transfer.success", null, false);
        }
    }

    [Theory]
    [InlineData(false, true, ErrorKind.Unavailable)]
    [InlineData(true, false, ErrorKind.Unauthorized)]
    public async Task Webhooks_fail_closed_without_a_secret_or_a_valid_signature(bool configured, bool valid, ErrorKind expected)
    {
        var provider = new Provider(configured, valid);
        var handler = new HandlePaymentWebhook(provider, null!, null!, null!, null!, null!, NullLogger<HandlePaymentWebhook>.Instance);

        var result = await handler.HandleAsync("{}"u8.ToArray(), "sig");

        Assert.Equal(expected, result.Error!.Kind);
        Assert.False(provider.ReadCalled);
    }
}
