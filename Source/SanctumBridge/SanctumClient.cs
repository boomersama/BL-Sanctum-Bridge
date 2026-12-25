using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SanctumBridge
{
	/// <summary>Why something didn't work, in the ways a player can do something about.</summary>
	internal enum Problem
	{
		Unreachable,
		Timeout,
		/// <summary>Something answers on the port, but not the way Sanctum does.</summary>
		NotSanctum,
		NoPlugin,
		PluginOff,
		/// <summary>Sanctum said no, and why.</summary>
		Refused
	}

	internal class SanctumException : Exception
	{
		public readonly Problem Problem;

		public SanctumException(Problem problem, string message = "") : base(message)
		{
			Problem = problem;
		}
	}

	/// <summary>
	/// Talks to Sanctum the way its own pages do. The address is always 127.0.0.1, no proxy is
	/// used and no redirect is followed, so a pawn can't end up anywhere but on this computer.
	/// What the bridge has to remember is kept in the storage of its plugin in Sanctum, which
	/// only answers while the plugin is on. Works on any thread, and knows nothing of the game.
	/// </summary>
	internal class SanctumClient
	{
		public const string Plugin = "sanctum-bridge";

		private const int MaxAnswer = 64 * 1024 * 1024;
		private static readonly Regex Id = new Regex("^[A-Za-z0-9_-]{1,100}$", RegexOptions.CultureInvariant);
		private static readonly JsonDocumentOptions Deep = new JsonDocumentOptions { MaxDepth = 256 };

		private static readonly HttpClient Http = new HttpClient(new SocketsHttpHandler
		{
			UseProxy = false,
			AllowAutoRedirect = false,
			UseCookies = false,
			ConnectTimeout = TimeSpan.FromSeconds(3),
			PooledConnectionIdleTimeout = TimeSpan.FromSeconds(10)
		})
		{
			Timeout = TimeSpan.FromSeconds(20),
			MaxResponseContentBufferSize = MaxAnswer
		};

		private readonly string address;

		public SanctumClient(int port)
		{
			address = "http://127.0.0.1:" + port + "/api/";
		}

		// ---------- the plugin's storage ----------

		/// <summary>What the plugin has under a key, or null. Also tells whether Sanctum is there
		/// with the plugin on, so ask this before sending anything.</summary>
		public Task<JsonNode> Stored(string key) => Storage("storage.get", new JsonObject { ["key"] = key });

		public Task Store(string key, JsonNode value) =>
			Storage("storage.set", new JsonObject { ["key"] = key, ["value"] = value });

		private async Task<JsonNode> Storage(string method, JsonObject about)
		{
			JsonObject call = new JsonObject { ["method"] = method, ["params"] = about };
			Answer answer = await Ask(HttpMethod.Post, "extensions/" + Plugin + "/rpc", Json(call));
			if (answer.Status == HttpStatusCode.Forbidden)
				throw await WhyNot(answer);
			JsonObject said = answer.Object();
			if (!said.ContainsKey("value"))
				throw new SanctumException(Problem.NotSanctum);
			return said["value"];
		}

		/// <summary>Sanctum says "off" about a plugin it doesn't have too. Those need different help.</summary>
		private async Task<SanctumException> WhyNot(Answer refusal)
		{
			JsonObject said = (await Ask(HttpMethod.Get, "extensions", null)).Object();
			if (!(said["extensions"] is JsonArray plugins))
				return new SanctumException(Problem.NotSanctum);
			JsonObject ours = plugins.OfType<JsonObject>().FirstOrDefault(p => CardParts.TextOf(p["id"]) == Plugin);
			if (ours == null)
				return new SanctumException(Problem.NoPlugin);
			return ours["enabled"] is JsonValue on && on.TryGetValue(out bool enabled) && enabled
				? refusal.Refusal() : new SanctumException(Problem.PluginOff);
		}

		// ---------- cards ----------

		/// <summary>The two kinds of cards, as they are in Sanctum's addresses.</summary>
		public const string Characters = "characters", Personas = "personas";

		/// <summary>Sanctum's ids of cards and lorebooks.</summary>
		public static bool IsId(string id) => id != null && Id.IsMatch(id);

		/// <summary>A card, or null when it was deleted.</summary>
		public async Task<JsonObject> Card(string kind, string id)
		{
			Answer answer = await Ask(HttpMethod.Get, At(kind, id), null);
			return answer.Status == HttpStatusCode.NotFound ? null
				: answer.Object()["card"] as JsonObject ?? throw new SanctumException(Problem.NotSanctum);
		}

		/// <summary>The ids of the cards that have a text in them somewhere.</summary>
		public async Task<List<string>> CardsWith(string kind, string text)
		{
			Answer answer = await Ask(HttpMethod.Get,
				kind + "?q=" + Uri.EscapeDataString("\"" + text.Replace("\"", "\" \"") + "\""), null);
			return answer.List().Select(CardParts.TextOf).Where(IsId).ToList();
		}

		/// <summary>Makes a new character, and returns its id.</summary>
		public Task<string> Create(JsonObject card) => New(Characters, "card", card);

		public async Task Save(string kind, string id, JsonObject card) =>
			(await Ask(HttpMethod.Put, At(kind, id), Json(card))).Object();

		public async Task<byte[]> Picture(string kind, string id) =>
			(await Ask(HttpMethod.Get, At(kind, id) + "/image", null)).Good().Body;

		public async Task SetPicture(string kind, string id, byte[] png) =>
			(await Ask(HttpMethod.Put, At(kind, id) + "/image", Png(png))).Object();

		/// <summary>Another picture of a card, next to the one on it.</summary>
		public async Task SetImage(string kind, string id, byte[] png) =>
			(await Ask(HttpMethod.Put, At(kind, id) + "/assets/" + CardParts.ImagePath, Png(png))).Object();

		// ---------- lorebooks ----------

		private const string Books = "lorebooks";

		/// <summary>A lorebook, or null when it was deleted.</summary>
		public async Task<JsonObject> Book(string id)
		{
			Answer answer = await Ask(HttpMethod.Get, At(Books, id), null);
			return answer.Status == HttpStatusCode.NotFound ? null : answer.Object();
		}

		/// <summary>Makes a new lorebook in Sanctum's library, and returns its id.</summary>
		public Task<string> CreateBook(JsonObject book) => New(Books, "book", book);

		public async Task SaveBook(string id, JsonObject book) =>
			(await Ask(HttpMethod.Put, At(Books, id), Json(book))).Object();

		private async Task<string> New(string kind, string name, JsonObject what)
		{
			Answer answer = await Ask(HttpMethod.Post, kind, Json(new JsonObject { [name] = what }));
			string id = CardParts.TextOf(answer.Object()["id"]);
			return IsId(id) ? id : throw new SanctumException(Problem.NotSanctum);
		}

		private static string At(string kind, string id) =>
			IsId(id) ? kind + "/" + id : throw new ArgumentException("Not an id");

		private static HttpContent Png(byte[] png)
		{
			ByteArrayContent picture = new ByteArrayContent(png);
			picture.Headers.ContentType = new MediaTypeHeaderValue("image/png");
			return picture;
		}

		// ---------- asking ----------

		private static HttpContent Json(JsonNode body) =>
			new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");

		private async Task<Answer> Ask(HttpMethod method, string path, HttpContent body)
		{
			try
			{
				using (HttpRequestMessage request = new HttpRequestMessage(method, address + path) { Content = body })
				{
					request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
					using (HttpResponseMessage response = await Http.SendAsync(request).ConfigureAwait(false))
						return new Answer(response.StatusCode, await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false));
				}
			}
			catch (OperationCanceledException)
			{
				throw new SanctumException(Problem.Timeout);
			}
			catch (Exception e) when (e is HttpRequestException || e is IOException)
			{
				throw new SanctumException(Problem.Unreachable);
			}
		}

		/// <summary>What came back. Something other than Sanctum may be on the port, so nothing in
		/// it is taken for granted.</summary>
		private class Answer
		{
			public readonly HttpStatusCode Status;
			public readonly byte[] Body;

			public Answer(HttpStatusCode status, byte[] body)
			{
				Status = status;
				Body = body;
			}

			/// <summary>The answer when it's a good one.</summary>
			public Answer Good() => Status == HttpStatusCode.OK || Status == HttpStatusCode.Created ? this
				: throw Refusal();

			/// <summary>A good answer's JSON object.</summary>
			public JsonObject Object() => Good().Read() as JsonObject ?? throw new SanctumException(Problem.NotSanctum);

			/// <summary>A good answer's JSON list.</summary>
			public JsonArray List() => Good().Read() as JsonArray ?? throw new SanctumException(Problem.NotSanctum);

			/// <summary>Sanctum always says why. What doesn't, isn't Sanctum.</summary>
			public SanctumException Refusal()
			{
				string message = CardParts.TextOf((Read() as JsonObject)?["message"]);
				return string.IsNullOrEmpty(message) || Status == HttpStatusCode.NotFound
					? new SanctumException(Problem.NotSanctum)
					: new SanctumException(Problem.Refused, message);
			}

			private JsonNode Read()
			{
				try
				{
					return JsonNode.Parse(Body, null, Deep);
				}
				catch (JsonException)
				{
					return null;
				}
			}
		}
	}
}
