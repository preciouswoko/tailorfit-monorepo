using System.Text;
using Serilog;
using Serilog.Configuration;
using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;

namespace TailorFit.BuildingBlocks.Infrastructure.Observability;

/// <summary>
/// Wrapping Serilog sink that rebuilds every <see cref="LogEvent"/> with redacted message template text,
/// redacted property values, and redacted exception details before forwarding to downstream sinks
/// (console JSON, OTLP, and test sinks alike).
/// </summary>
public sealed class RedactingLogEventSink(ILogEventSink inner) : ILogEventSink, IDisposable
{
    private readonly ILogEventSink _inner = inner;

    public void Emit(LogEvent logEvent) => _inner.Emit(Redact(logEvent));

    public void Dispose()
    {
        if (_inner is IDisposable disposable) disposable.Dispose();
    }

    public static LogEvent Redact(LogEvent logEvent)
    {
        var template = RedactTemplate(logEvent.MessageTemplate);
        var properties = new List<LogEventProperty>(logEvent.Properties.Count);
        foreach (var (name, value) in logEvent.Properties)
        {
            var sanitizedValue = PiiRedaction.IsSensitivePropertyName(name)
                ? new ScalarValue(PiiRedaction.Placeholder)
                : RedactValue(value);
            properties.Add(new LogEventProperty(name, sanitizedValue));
        }

        var exception = logEvent.Exception is null ? null : RedactedException.From(logEvent.Exception);
        return new LogEvent(
            logEvent.Timestamp,
            logEvent.Level,
            exception,
            template,
            properties,
            logEvent.TraceId ?? default,
            logEvent.SpanId ?? default);
    }

    private static MessageTemplate RedactTemplate(MessageTemplate original)
    {
        var changed = false;
        var tokens = new List<MessageTemplateToken>();
        var raw = new StringBuilder();

        foreach (var token in original.Tokens)
        {
            if (token is TextToken textToken)
            {
                var masked = PiiRedaction.Mask(textToken.Text);
                if (!string.Equals(masked, textToken.Text, StringComparison.Ordinal))
                {
                    changed = true;
                    tokens.Add(new TextToken(masked));
                    raw.Append(masked);
                    continue;
                }
                tokens.Add(textToken);
                raw.Append(textToken.Text);
            }
            else
            {
                tokens.Add(token);
                raw.Append(token.ToString());
            }
        }

        return changed ? new MessageTemplate(raw.ToString(), tokens) : original;
    }

    private static LogEventPropertyValue RedactValue(LogEventPropertyValue value) => value switch
    {
        ScalarValue { Value: string s } => new ScalarValue(PiiRedaction.Mask(s)),
        ScalarValue { Value: Uri uri } => new ScalarValue(PiiRedaction.Mask(uri.OriginalString)),
        SequenceValue seq => new SequenceValue(seq.Elements.Select(RedactValue)),
        StructureValue structure => new StructureValue(
            structure.Properties.Select(p =>
                new LogEventProperty(
                    p.Name,
                    PiiRedaction.IsSensitivePropertyName(p.Name)
                        ? new ScalarValue(PiiRedaction.Placeholder)
                        : RedactValue(p.Value))),
            structure.TypeTag),
        DictionaryValue dict => new DictionaryValue(
            dict.Elements.Select(kv =>
            {
                var keyText = kv.Key.Value is Uri keyUri ? keyUri.OriginalString : kv.Key.Value?.ToString();
                var maskedKey = kv.Key.Value switch
                {
                    string ks => new ScalarValue(PiiRedaction.Mask(ks)),
                    Uri ku => new ScalarValue(PiiRedaction.Mask(ku.OriginalString)),
                    _ => kv.Key
                };
                var maskedValue = PiiRedaction.IsSensitivePropertyName(keyText)
                    ? new ScalarValue(PiiRedaction.Placeholder)
                    : RedactValue(kv.Value);
                return new KeyValuePair<ScalarValue, LogEventPropertyValue>(maskedKey, maskedValue);
            })),
        _ => value
    };

    private sealed class RedactedException : Exception
    {
        private readonly string _originalTypeName;
        private readonly string? _redactedStackTrace;

        private RedactedException(string originalTypeName, string message, string? stackTrace, Exception? inner)
            : base(message, inner)
        {
            _originalTypeName = originalTypeName;
            _redactedStackTrace = stackTrace;
        }

        public static RedactedException From(Exception ex) => new(
            ex.GetType().FullName ?? ex.GetType().Name,
            PiiRedaction.Mask(ex.Message),
            ex.StackTrace is null ? null : PiiRedaction.Mask(ex.StackTrace),
            ex.InnerException is null ? null : From(ex.InnerException));

        public override string? StackTrace => _redactedStackTrace;

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.Append(_originalTypeName);
            if (!string.IsNullOrEmpty(Message))
            {
                sb.Append(": ").Append(Message);
            }
            if (InnerException is not null)
            {
                sb.Append(" ---> ").Append(InnerException);
                sb.AppendLine().Append("   --- End of inner exception stack trace ---");
            }
            if (!string.IsNullOrEmpty(_redactedStackTrace))
            {
                sb.AppendLine().Append(_redactedStackTrace);
            }
            return sb.ToString();
        }
    }
}

public static class RedactingSinkExtensions
{
    public static LoggerConfiguration Redacted(
        this LoggerSinkConfiguration sinkConfiguration,
        Action<LoggerSinkConfiguration> configure,
        LogEventLevel restrictedToMinimumLevel = LevelAlias.Minimum) =>
        sinkConfiguration.Sink(
            LoggerSinkConfiguration.Wrap(inner => new RedactingLogEventSink(inner), configure),
            restrictedToMinimumLevel);
}
