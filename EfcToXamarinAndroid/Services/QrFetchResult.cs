namespace EfcToXamarinAndroid.Core.Services
{
    /// <summary>Typed QR fetch outcomes (W2-12) — no bare nulls, no false success.</summary>
    public enum QrErrorKind { None, Network, Http, NoConfig, Parse, Empty, ZeroTotal }

    public sealed class QrFetchResult
    {
        public Receipt? Receipt { get; }
        public QrErrorKind Error { get; }
        public string? Message { get; }
        public bool Success => Error == QrErrorKind.None && Receipt != null;

        private QrFetchResult(Receipt? receipt, QrErrorKind error, string? message)
        {
            Receipt = receipt;
            Error = error;
            Message = message;
        }

        public static QrFetchResult Ok(Receipt receipt) => new(receipt, QrErrorKind.None, null);
        public static QrFetchResult Fail(QrErrorKind kind, string? message = null, Receipt? receipt = null)
            => new(receipt, kind, message);
    }
}
