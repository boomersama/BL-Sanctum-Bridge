using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Verse;

namespace SanctumBridge
{
	/// <summary>What Sanctum said.</summary>
	public class BridgeAnswer
	{
		/// <summary>The HTTP status, or 0 when nothing answered.</summary>
		public int Status;
		/// <summary>created, updated, exists, or what went wrong.</summary>
		public string Code = "";
		public string Name = "";
		public string Message = "";
		/// <summary>Parts of the card that kept what was written in Sanctum.</summary>
		public List<string> Kept = new List<string>();

		public bool Ok => Status == 200 || Status == 201;

		/// <summary>What went wrong, in words for the player.</summary>
		public string Problem()
		{
			int port = SanctumBridgeMod.Settings.port;
			switch (Code)
			{
				case "off":
					return "BLSanctumBridge.Problem.Off".Translate();
				case "key":
					return "BLSanctumBridge.Problem.Key".Translate();
				case "timeout":
					return "BLSanctumBridge.Problem.Timeout".Translate();
				case "unreachable":
					return "BLSanctumBridge.Problem.Unreachable".Translate(port);
				case "bad":
				case "device":
				case "failed":
					return "BLSanctumBridge.Problem.Refused".Translate(Message);
				default:
					return "BLSanctumBridge.Problem.NoBridge".Translate(port);
			}
		}
	}

	/// <summary>
	/// Talks to Sanctum. The address is always 127.0.0.1, no proxy is used and no redirect is
	/// followed, so the key and the pawn can't end up anywhere but on this computer.
	/// </summary>
	public static class BridgeClient
	{
		private const int MaxAnswer = 64 * 1024;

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

		public static Task<BridgeAnswer> Test() => Ask(HttpMethod.Get, null);

		public static Task<BridgeAnswer> Send(string json) => Ask(HttpMethod.Post, json);

		private static async Task<BridgeAnswer> Ask(HttpMethod method, string json)
		{
			string key = BridgeKey.Value;
			if (key == null)
				return new BridgeAnswer { Code = "key" };
			string url = "http://127.0.0.1:" + SanctumBridgeMod.Settings.port + "/api/bridge/cards";
			try
			{
				using (HttpRequestMessage request = new HttpRequestMessage(method, url))
				{
					request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
					if (json != null)
						request.Content = new StringContent(json, Encoding.UTF8, "application/json");
					using (HttpResponseMessage response = await Http.SendAsync(request))
						return Read(response.StatusCode, await response.Content.ReadAsStringAsync());
				}
			}
			catch (OperationCanceledException)
			{
				return new BridgeAnswer { Code = "timeout" };
			}
			catch (HttpRequestException)
			{
				return new BridgeAnswer { Code = "unreachable" };
			}
		}

		/// <summary>Reads the answer. Something other than Sanctum may be on the port, so nothing
		/// in it is taken for granted.</summary>
		private static BridgeAnswer Read(HttpStatusCode status, string text)
		{
			BridgeAnswer answer = new BridgeAnswer { Status = (int)status };
			try
			{
				using (JsonDocument json = JsonDocument.Parse(text))
				{
					JsonElement root = json.RootElement;
					if (root.ValueKind != JsonValueKind.Object)
						return new BridgeAnswer { Status = 0 };
					if (root.TryGetProperty("ok", out JsonElement ok) && ok.ValueKind == JsonValueKind.True)
						answer.Code = "ok";
					else
						answer.Code = Short(root, "code");
					answer.Name = Short(root, "name");
					answer.Message = Short(root, "message");
					if (root.TryGetProperty("kept", out JsonElement kept) && kept.ValueKind == JsonValueKind.Array)
						foreach (JsonElement part in kept.EnumerateArray())
							if (part.ValueKind == JsonValueKind.String && answer.Kept.Count < 200)
								answer.Kept.Add(part.GetString());
				}
			}
			catch (JsonException)
			{
				return new BridgeAnswer { Status = 0 };
			}
			// A 200 without a word we know isn't from the bridge.
			if (answer.Ok && answer.Code != "ok" && answer.Code != "created" && answer.Code != "updated")
				answer.Status = 0;
			return answer;
		}

		private static string Short(JsonElement root, string name)
		{
			if (!root.TryGetProperty(name, out JsonElement v) || v.ValueKind != JsonValueKind.String)
				return "";
			return v.GetString().StripTags().Truncate(200);
		}

		private static string Truncate(this string text, int length) =>
			text.Length <= length ? text : text.Substring(0, length) + "...";
	}
}
