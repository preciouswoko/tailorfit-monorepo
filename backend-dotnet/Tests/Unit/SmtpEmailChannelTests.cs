using System.Net.Mail;
using System.Net.Sockets;
using TailorFit.Modules.Notification.Infrastructure.Channels;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class SmtpEmailChannelTests
{
    [Fact]
    public void Only_an_unreachable_server_pauses_email_for_everyone()
    {
        Assert.True(SmtpEmailChannel.MeansUnreachable(new OperationCanceledException()));
        Assert.True(SmtpEmailChannel.MeansUnreachable(new SocketException()));
        Assert.True(SmtpEmailChannel.MeansUnreachable(new SmtpException(SmtpStatusCode.GeneralFailure)));

        Assert.False(SmtpEmailChannel.MeansUnreachable(new FormatException()));
        Assert.False(SmtpEmailChannel.MeansUnreachable(new SmtpFailedRecipientException(SmtpStatusCode.MailboxUnavailable, "a@b.test")));
        Assert.False(SmtpEmailChannel.MeansUnreachable(new SmtpException(SmtpStatusCode.MailboxUnavailable)));
    }
}
