using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EfcToXamarinAndroid.Core.Configs.ManagerCore;
using EfcToXamarinAndroid.Core.Diagnostics;
using EfcToXamarinAndroid.Core.Parsers;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;
using MimeKit;

namespace EfcToXamarinAndroid.Core.Services
{
    public class EmailService : IEmailService
    {
        private readonly AppConfiguration _configuration;
        private readonly ReceiptParser _receiptParser;
        private readonly ReceiptProcessor _receiptProcessor;
        private readonly OAuthService _oauthService;
        private readonly IAppLogger? _logger;
        private readonly ProcessedEmailStore _processedStore;

        /// <summary>Per-message failures of the last fetch (W2-9) — surfaced, not swallowed.</summary>
        public List<string> LastFetchFailures { get; private set; } = new List<string>();

        public EmailService(AppConfiguration configuration, ReceiptParser receiptParser, OAuthService oauthService, ReceiptProcessor receiptProcessor, IAppLogger? logger = null, ProcessedEmailStore? processedStore = null)
        {
            _configuration = configuration;
            _receiptParser = receiptParser;
            _oauthService = oauthService;
            _receiptProcessor = receiptProcessor;
            _logger = logger;
            _processedStore = processedStore ?? new ProcessedEmailStore();
        }

        public async Task SyncReceiptsAsync()
        {
            using var scope = _logger?.BeginCorrelation("email-sync");
            _logger?.Breadcrumb("email.sync");
            try
            {
                var receipts = await FetchReceiptsAsync();
                if (receipts.Count > 0)
                {
                    await _receiptProcessor.ProcessReceiptsAsync(receipts);
                }

                if (LastFetchFailures.Count > 0)
                {
                    _logger?.LogWarning("Email.SyncPartial", "Email sync completed with per-message failures", null,
                        new Dictionary<string, object?> { ["failures"] = LastFetchFailures.Count });
                }

                _logger?.LogInfo("Email.SyncCompleted", "Email receipt sync completed",
                    new Dictionary<string, object?> { ["receipts"] = receipts.Count });
            }
            catch (Exception ex)
            {
                _logger?.LogError("Email.SyncFailed", ex, "Email receipt sync failed");
                throw;
            }
        }

        public async Task<bool> TestConnectionAsync()
        {
            var settings = _configuration.EmailSettings;
            _logger?.Breadcrumb("email.test");

            if (string.IsNullOrEmpty(settings.ImapHost))
                throw new Exception("Не указан IMAP хост.");

            if (settings.ImapPort <= 0)
                throw new Exception("Не указан порт IMAP.");

            if (string.IsNullOrEmpty(settings.Email))
                throw new Exception("Не указан Email адрес.");

            if (settings.UseOAuth)
            {
                if (string.IsNullOrEmpty(settings.AccessToken) && string.IsNullOrEmpty(settings.RefreshToken))
                    throw new Exception("Для OAuth2 требуется авторизация (AccessToken/RefreshToken отсутствует).");
            }
            else
            {
                if (string.IsNullOrEmpty(settings.Password))
                    throw new Exception("Не указан пароль приложения.");
            }

            try
            {
                using (var client = new ImapClient())
                {
                    await ConnectAsync(client, settings);
                    await client.DisconnectAsync(true);
                    return true;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Email Connection Test Failed: {ex.Message}");
                _logger?.LogWarning("Email.ConnectionTestFailed", "Email connection test failed", ex);
                throw new Exception($"Ошибка подключения: {ex.Message}");
            }
        }

        public async Task<List<Receipt>> FetchReceiptsAsync()
        {
            var settings = _configuration.EmailSettings;
            var receipts = new List<Receipt>();
            _logger?.Breadcrumb("email.fetch", new Dictionary<string, object?>
            {
                ["folder"] = string.IsNullOrEmpty(settings.FolderToScan) ? "INBOX" : settings.FolderToScan
            });

            // --- ИСПРАВЛЕННАЯ ПРОВЕРКА ---
            // Для OAuth пароль не нужен, но нужен Email и AccessToken. 
            // Хост проверяем всегда.
            bool isHostValid = !string.IsNullOrEmpty(settings.ImapHost);
            bool isAuthValid = settings.UseOAuth
                ? (!string.IsNullOrEmpty(settings.Email) && !string.IsNullOrEmpty(settings.AccessToken))
                : (!string.IsNullOrEmpty(settings.Email) && !string.IsNullOrEmpty(settings.Password));

            if (!isHostValid || !isAuthValid)
            {
                Console.WriteLine("[EmailService] Validation failed: Check ImapHost, Email or Credentials.");
                _logger?.LogWarning("Email.SettingsIncomplete", "Email settings are incomplete",
                    null, new Dictionary<string, object?>
                    {
                        ["hostValid"] = isHostValid,
                        ["authValid"] = isAuthValid,
                        ["useOAuth"] = settings.UseOAuth
                    });
                return receipts;
            }
            // ----------------------------

            try
            {
                using (var client = new ImapClient())
                {
                    // Здесь ConnectAsync должен уметь работать с OAuth2
                    await ConnectAsync(client, settings);

                    var folderName = string.IsNullOrEmpty(settings.FolderToScan) ? "INBOX" : settings.FolderToScan;
                    var inbox = client.GetFolder(folderName);
                    await inbox.OpenAsync(FolderAccess.ReadOnly);

                    // Поиск писем (оставляем вашу логику)
                    SearchQuery query = SearchQuery.All;
                    if (!string.IsNullOrEmpty(settings.SenderFilter))
                        query = SearchQuery.FromContains(settings.SenderFilter);

                    if (!string.IsNullOrEmpty(settings.SubjectFilter))
                    {
                        var subjectQuery = SearchQuery.SubjectContains(settings.SubjectFilter);
                        query = query == SearchQuery.All ? subjectQuery : query.And(subjectQuery);
                    }

                    var uids = await inbox.SearchAsync(query);
                    var uidValidity = inbox.UidValidity;
                    // W2-1/W2-10: skip fingerprints already processed (idempotent
                    // re-sync), oldest-first, no silent Take(20) cap.
                    var toProcess = _processedStore.SelectUidsToProcess(uidValidity, uids.Select(u => u.Id));
                    LastFetchFailures.Clear();

                    foreach (var uid in toProcess)
                    {
                        try
                        {
                            var message = await inbox.GetMessageAsync(new UniqueId(uid));
                            var extracted = await ExtractReceiptsFromMessageAsync(message);
                            receipts.AddRange(extracted);
                            _processedStore.MarkProcessed(uidValidity, uid);
                        }
                        catch (Exception ex)
                        {
                            // W2-9: one bad message must not kill the batch; report it.
                            Console.WriteLine($"[EmailService] Failed to process email UID {uid}: {ex.Message}");
                            LastFetchFailures.Add($"UID {uid}: {ex.Message}");
                            _logger?.LogWarning("Email.MessageFailed", "Failed to process email message", ex,
                                new Dictionary<string, object?> { ["uid"] = uid });
                        }
                    }
                    await client.DisconnectAsync(true);
                }
            }
            catch (MailKit.Security.AuthenticationException authEx)
            {
                Console.WriteLine($"[EmailService] Auth failed: {authEx.Message}");
                _logger?.LogWarning("Email.AuthFailed", "Email authentication failed", authEx);
                throw new Exception("Ошибка аутентификации. Проверьте токен или пароль.", authEx);
            }
            catch (MailKit.Net.Imap.ImapProtocolException imapEx)
            {
                Console.WriteLine($"[EmailService] IMAP error: {imapEx.Message}");
                _logger?.LogWarning("Email.ImapFailed", "IMAP protocol error", imapEx);
                throw new Exception("Ошибка IMAP протокола. Проверьте настройки сервера.", imapEx);
            }
            catch (System.Net.Sockets.SocketException socketEx)
            {
                Console.WriteLine($"[EmailService] Network error: {socketEx.Message}");
                _logger?.LogWarning("Email.NetworkFailed", "Email network error", socketEx);
                throw new Exception("Ошибка сети. Проверьте подключение к интернету.", socketEx);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[EmailService] Unexpected error: {ex}");
                _logger?.LogError("Email.FetchFailed", ex, "Failed to fetch email receipts");
                throw new Exception($"Ошибка при получении писем: {ex.Message}", ex);
            }

            _logger?.LogInfo("Email.Fetched", "Email receipts fetched",
                new Dictionary<string, object?> { ["receipts"] = receipts.Count });

            return receipts;
        }

        /// <summary>
        /// Extracts at most one receipt from a message (W2-8/W2-9): HTML is
        /// stripped/entity-decoded, PDF pages are joined with '\n', and the
        /// best candidate (largest total) wins — a truncated body total must
        /// not suppress a correct PDF total. Per-part failures are recorded
        /// in <see cref="LastFetchFailures"/> and never abort the message.
        /// </summary>
        public async Task<List<Receipt>> ExtractReceiptsFromMessageAsync(MimeMessage message)
        {
            var result = new List<Receipt>();
            if (message == null) return result;

            var sender = message.From.Mailboxes.FirstOrDefault()?.Address;
            Console.WriteLine($"[EmailService] Processing email from: {sender}, Subject: {message.Subject}");

            Receipt? bodyReceipt = null;
            try
            {
                var htmlText = string.IsNullOrEmpty(message.HtmlBody) ? null : EmailTextExtractor.StripHtml(message.HtmlBody);
                var bodyText = !string.IsNullOrEmpty(htmlText) ? htmlText : message.TextBody;
                if (!string.IsNullOrEmpty(bodyText))
                {
                    bodyReceipt = _receiptParser.Parse(bodyText, sender, true);
                }
            }
            catch (Exception ex)
            {
                LastFetchFailures.Add($"body: {ex.Message}");
                _logger?.LogWarning("Email.BodyParseFailed", "Failed to parse email body", ex);
            }

            var pdfReceipts = new List<Receipt>();
            try
            {
                var pdfParts = FindPdfParts(message.Body);
                foreach (var pdfPart in pdfParts)
                {
                    try
                    {
                        using (var stream = new System.IO.MemoryStream())
                        {
                            await pdfPart.Content.DecodeToAsync(stream);
                            stream.Position = 0;
                            using (var document = UglyToad.PdfPig.PdfDocument.Open(stream))
                            {
                                var text = string.Join("\n", document.GetPages().Select(p => p.Text));
                                var receipt = _receiptParser.Parse(text, sender, true);
                                if (receipt != null && receipt.TotalSum > 0)
                                    pdfReceipts.Add(receipt);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[EmailService] Error parsing PDF {pdfPart.FileName}: {ex.Message}");
                        LastFetchFailures.Add($"pdf {pdfPart.FileName}: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                LastFetchFailures.Add($"pdf-parts: {ex.Message}");
            }

            var best = SelectBestReceipt(bodyReceipt, pdfReceipts);
            if (best != null && best.TotalSum > 0)
            {
                Console.WriteLine($"[EmailService] Found valid receipt. Sum: {best.TotalSum}");
                result.Add(best);
            }

            return result;
        }

        /// <summary>Largest total wins; ties keep the body candidate (W2-8 confidence rule).</summary>
        public static Receipt? SelectBestReceipt(Receipt? bodyReceipt, IEnumerable<Receipt> pdfReceipts)
        {
            var best = bodyReceipt;
            if (pdfReceipts == null) return best;
            foreach (var candidate in pdfReceipts)
            {
                if (candidate == null) continue;
                if (best == null || candidate.TotalSum > best.TotalSum)
                    best = candidate;
            }
            return best;
        }

        /// <summary>
        /// Рекурсивно ищет все PDF-части в структуре MIME-сообщения
        /// </summary>
        private List<MimePart> FindPdfParts(MimeEntity entity)
        {
            var pdfParts = new List<MimePart>();
            
            if (entity is MimePart part)
            {
                // Проверяем MIME-тип и расширение файла
                bool hasPdfExtension = part.FileName?.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) == true;
                bool isPdf = part.ContentType?.MimeType == "application/pdf" ||
                             (part.ContentType?.MimeType == "application/octet-stream" && hasPdfExtension);
                
                if (isPdf)
                {
                    pdfParts.Add(part);
                }
            }
            else if (entity is Multipart multipart)
            {
                // Рекурсивно обходим все части multipart
                foreach (var child in multipart)
                {
                    pdfParts.AddRange(FindPdfParts(child));
                }
            }
            else if (entity is MessagePart messagePart)
            {
                // Обрабатываем вложенные сообщения (forwarded emails)
                if (messagePart.Message?.Body != null)
                {
                    pdfParts.AddRange(FindPdfParts(messagePart.Message.Body));
                }
            }
            
            return pdfParts;
        }


        private async Task ConnectAsync(ImapClient client, EmailSettings settings)
        {
             await client.ConnectAsync(settings.ImapHost, settings.ImapPort, settings.UseSsl);

             if (settings.UseOAuth)
             {
                 await RefreshTokenIfNeededAsync(settings);

                 if (string.IsNullOrEmpty(settings.AccessToken))
                     throw new InvalidOperationException("OAuth selected but AccessToken is empty.");

                 var oauth2 = new SaslMechanismOAuth2(settings.Email, settings.AccessToken);
                 await client.AuthenticateAsync(oauth2);
             }
             else
             {
                 await client.AuthenticateAsync(settings.Email, settings.Password);
             }
        }

        private async Task RefreshTokenIfNeededAsync(EmailSettings settings)
        {
            // Refresh if token is missing or expiring in less than 5 minutes
            bool needsRefresh = string.IsNullOrEmpty(settings.AccessToken) || 
                               (settings.TokenExpiry.HasValue && settings.TokenExpiry.Value < DateTime.Now.AddMinutes(5));

            if (needsRefresh && !string.IsNullOrEmpty(settings.RefreshToken))
            {
                Console.WriteLine($"[EmailService] Access token expired or missing. Refreshing via {settings.OAuthProvider}...");
                try
                {
                    // Определяем провайдера и получаем credentials
                    string clientId;
                    string clientSecret;
                    string providerName = settings.OAuthProvider ?? "Google";

                    if (providerName.Equals("Yandex", StringComparison.OrdinalIgnoreCase))
                    {
                        clientId = !string.IsNullOrEmpty(settings.ClientId) ? settings.ClientId : Configs.YandexAuthConfig.Default.ClientId;
                        clientSecret = !string.IsNullOrEmpty(settings.ClientSecret) ? settings.ClientSecret : Configs.YandexAuthConfig.Default.ClientSecret;
                    }
                    else // Google
                    {
                        clientId = !string.IsNullOrEmpty(settings.ClientId) ? settings.ClientId : Configs.GoogleAuthConfig.Default.ClientId;
                        clientSecret = !string.IsNullOrEmpty(settings.ClientSecret) ? settings.ClientSecret : Configs.GoogleAuthConfig.Default.ClientSecret;
                    }

                    var response = await _oauthService.RefreshTokenAsync(providerName, settings.RefreshToken, clientId, clientSecret);
                    
                    settings.AccessToken = response.AccessToken;
                    settings.TokenExpiry = DateTime.Now.AddSeconds(response.ExpiresIn);
                    
                    // Note: Google might not return a new refresh token if it's still valid
                    if (!string.IsNullOrEmpty(response.RefreshToken))
                    {
                        settings.RefreshToken = response.RefreshToken;
                    }

                    Console.WriteLine($"[EmailService] Token refreshed successfully. New expiry: {settings.TokenExpiry}");
                    
                    // Save configuration
                    ConfigurationManager.ConfigManager.Save();
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[EmailService] Failed to refresh token: {ex.Message}");
                    // We don't throw here to allow following authentication attempt to fail naturally
                }
            }
        }
    }
}
