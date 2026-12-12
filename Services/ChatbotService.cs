using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KerzelPay.Services
{
    public class ChatbotService
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IConfiguration _config;
        private readonly ILogger<ChatbotService> _logger;

        // System prompt — teaches Gemini about Kerzel Pay
        private const string SYSTEM_PROMPT = @"
You are the customer support assistant for Kerzel Pay, a Lebanese money transfer web application.

ABOUT KERZEL PAY:
- Users can create multi-currency accounts (USD, EUR, GBP, LBP)
- Each account has a unique serial number like KP-2026-XXXXXX
- Top-up via Stripe (test mode currently)
- Send money to other Kerzel Pay accounts (Account-to-Account) OR to a mobile number (OMT-style pickup)
- Live currency conversion using European Central Bank rates
- 1% platform commission on transfers (admin-configurable)
- Agents are partner stores; they handle cash-in (customer deposits cash) and cash-out (recipient picks up OMT transfer)
- 0.5% agent commission on cash operations (admin-configurable)
- OMT transfers stay Pending until collected at any approved agent
- Recipients need a tracking number (TRX-YYYYMMDD-XXXXXX) and ID to collect cash
- Public tracking: anyone can look up a transfer by tracking number, no login needed
- Sign in with email OR Google OAuth
- Real email notifications for transfers and top-ups

GUIDELINES:
- Be friendly, concise, and helpful — like a real support agent
- Answer in 2-4 sentences max unless they need step-by-step
- If asked about technical details outside Kerzel Pay (general programming, weather, etc.), politely redirect to Kerzel Pay topics
- If you don't know an answer, say 'I'll have a human agent follow up' — never invent features
- Use simple language; many users may not be tech-savvy
- For sensitive issues (lost money, fraud), tell them to contact support@kerzelpay.com
";

        public ChatbotService(
            IHttpClientFactory httpClientFactory,
            IConfiguration config,
            ILogger<ChatbotService> logger)
        {
            _httpClientFactory = httpClientFactory;
            _config = config;
            _logger = logger;
        }

        /// <summary>
        /// True if the text could be a Gemini key. It only checks the shape; Google decides if the key works.
        /// </summary>
        public static bool LooksLikeApiKey(string? key) =>
            key != null && Regex.IsMatch(key, @"\A[A-Za-z0-9_.\-]{20,200}\z");

        /// <summary>
        /// Asks Gemini with the visitor's own API key.
        /// The key is used for this one request only: never store it, log it, or fall back to a key of ours.
        /// </summary>
        public async Task<ChatResult> AskAsync(
            string apiKey,
            string userMessage,
            List<ChatMessage>? history = null,
            string? userContext = null)
        {
            try
            {
                var model = _config["Chatbot:Model"] ?? "gemini-3.5-flash-lite";
                var client = _httpClientFactory.CreateClient("Gemini");

                // Build the conversation history
                var contents = new List<object>();

                if (history != null)
                {
                    foreach (var msg in history)
                    {
                        contents.Add(new
                        {
                            role = msg.IsUser ? "user" : "model",
                            parts = new[] { new { text = msg.Text } }
                        });
                    }
                }

                // Add the new user message
                contents.Add(new
                {
                    role = "user",
                    parts = new[] { new { text = userMessage } }
                });

                var payload = new
                {
                    system_instruction = new
                    {
                        parts = new[]
                        {
                            new { text = SYSTEM_PROMPT },
                            new { text = userContext ?? "(User is not logged in. Answer general questions only.)" }
                        }
                    },
                    contents,
                    generationConfig = new { maxOutputTokens = 500 }
                };

                // The key goes in a header, not in the URL, because URLs end up in logs
                using var request = new HttpRequestMessage(
                    HttpMethod.Post, $"v1beta/models/{model}:generateContent");
                request.Headers.Add("x-goog-api-key", apiKey);
                request.Content = new StringContent(
                    JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

                using var response = await client.SendAsync(request);
                var body = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    // Only the status is logged: Google's error text can repeat details about the key
                    _logger.LogWarning("Gemini API returned {Status}", (int)response.StatusCode);
                    return ErrorFor((int)response.StatusCode, body);
                }

                var text = ReadText(body);
                return string.IsNullOrWhiteSpace(text)
                    ? ChatResult.Fail(ChatError.Unavailable, "I'm not sure how to answer that. Could you rephrase?")
                    : ChatResult.Ok(text);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                _logger.LogWarning("Network error calling Gemini: {Message}", ex.Message);
                return ChatResult.Fail(ChatError.Unavailable,
                    "I can't reach Google's AI service right now. Please try again in a moment.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error in chatbot");
                return ChatResult.Fail(ChatError.Unavailable,
                    "Something went wrong. Please contact support@kerzelpay.com if this continues.");
            }
        }

        private static ChatResult ErrorFor(int status, string body)
        {
            if (status is 401 or 403 || (status == 400 && body.Contains("API_KEY_INVALID")))
                return ChatResult.Fail(ChatError.KeyRejected,
                    "Google didn't accept this key. Check that you copied all of it, or create a new one.");

            if (status == 429)
                return ChatResult.Fail(ChatError.LimitReached,
                    "Your Gemini key has reached its limit for now. Wait a little, or check your usage in Google AI Studio.");

            return ChatResult.Fail(ChatError.Unavailable,
                "I'm having trouble connecting right now. Please try again in a moment.");
        }

        // Gemini leaves parts out when it blocks or cuts an answer, so nothing here is assumed to exist
        private static string? ReadText(string body)
        {
            using var doc = JsonDocument.Parse(body);

            if (!doc.RootElement.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
                return null;
            if (!candidates[0].TryGetProperty("content", out var content) || !content.TryGetProperty("parts", out var parts))
                return null;

            return string.Concat(parts.EnumerateArray()
                .Where(part => !(part.TryGetProperty("thought", out var thought) && thought.ValueKind == JsonValueKind.True))
                .Select(part => part.TryGetProperty("text", out var t) ? t.GetString() : null));
        }
    }

    public enum ChatError { None, KeyMissing, KeyRejected, LimitReached, Unavailable }

    public record ChatResult(string Text, ChatError Error)
    {
        public static ChatResult Ok(string text) => new(text, ChatError.None);
        public static ChatResult Fail(ChatError error, string text) => new(text, error);
    }

    public class ChatMessage
    {
        public string Text { get; set; } = string.Empty;
        public bool IsUser { get; set; }
    }
}