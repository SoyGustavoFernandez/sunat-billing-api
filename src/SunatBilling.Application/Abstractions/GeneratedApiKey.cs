namespace SunatBilling.Application.Abstractions;

public sealed record GeneratedApiKey(string PlainText, string Prefix, byte[] Hash);
