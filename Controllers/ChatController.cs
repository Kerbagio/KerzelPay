using KerzelPay.Services;
using Microsoft.AspNetCore.Mvc;

namespace KerzelPay.Controllers
{
    [Route("api/chat")]
    [ApiController]
    public class ChatController : ControllerBase
    {
        // Each visitor brings their own Gemini key. Their browser sends it with every message.
        private const string KEY_HEADER = "X-Gemini-Key";

        private readonly ChatbotService _chatbot;
        private readonly UserContextBuilder _contextBuilder;

        public ChatController(
            ChatbotService chatbot,
            UserContextBuilder contextBuilder)
        {
            _chatbot = chatbot;
            _contextBuilder = contextBuilder;
        }

        [HttpPost("ask")]
        public async Task<IActionResult> Ask([FromBody] ChatRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.Message))
                return BadRequest(new { error = "Message cannot be empty." });

            var apiKey = Request.Headers[KEY_HEADER].ToString().Trim();
            if (apiKey.Length == 0)
                return Error(ChatResult.Fail(ChatError.KeyMissing, "Add your own Gemini API key to start chatting."));
            if (!ChatbotService.LooksLikeApiKey(apiKey))
                return Error(ChatResult.Fail(ChatError.KeyRejected, "That doesn't look like a Gemini API key."));

            // Build user context if logged in (null if anonymous)
            var userContext = await _contextBuilder.BuildContextAsync(User);

            var result = await _chatbot.AskAsync(apiKey, req.Message, req.History, userContext);

            return result.Error == ChatError.None ? Ok(new { reply = result.Text }) : Error(result);
        }

        private ObjectResult Error(ChatResult result)
        {
            var status = result.Error switch
            {
                ChatError.KeyMissing or ChatError.KeyRejected => StatusCodes.Status400BadRequest,
                ChatError.LimitReached => StatusCodes.Status429TooManyRequests,
                _ => StatusCodes.Status503ServiceUnavailable
            };
            return StatusCode(status, new { code = result.Error.ToString(), error = result.Text });
        }
    }

    public class ChatRequest
    {
        public string Message { get; set; } = string.Empty;
        public List<ChatMessage>? History { get; set; }
    }
}