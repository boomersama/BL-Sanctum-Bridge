using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Xunit;

namespace SanctumBridge.Tests
{
	/// <summary>The little of Sanctum that the bridge uses, in memory.</summary>
	internal sealed class FakeSanctum : IDisposable
	{
		private readonly HttpListener http = new HttpListener();
		public readonly int Port;
		public readonly JsonObject Storage = new JsonObject();
		public readonly Dictionary<string, JsonObject> Cards = new Dictionary<string, JsonObject>();
		/// <summary>The cards that are personas. All ids are different, as in Sanctum.</summary>
		public readonly HashSet<string> Personas = new HashSet<string>();
		public readonly Dictionary<string, JsonObject> Books = new Dictionary<string, JsonObject>();
		public readonly Dictionary<string, byte[]> Pictures = new Dictionary<string, byte[]>();
		/// <summary>Other files of cards, by id and path.</summary>
		public readonly Dictionary<string, byte[]> Assets = new Dictionary<string, byte[]>();
		public readonly List<string> Asked = new List<string>();
		public bool Installed = true, On = true;
		/// <summary>When set, everything gets this answer instead.</summary>
		public (int status, string body)? Always;
		/// <summary>The one request that fails, counted from now on.</summary>
		public int FailAt = -1;
		/// <summary>What someone does in Sanctum just before each request, which it gets the body of.</summary>
		public Action<string> Meanwhile;

		public FakeSanctum()
		{
			TcpListener free = new TcpListener(IPAddress.Loopback, 0);
			free.Start();
			Port = ((IPEndPoint)free.LocalEndpoint).Port;
			free.Stop();
			http.Prefixes.Add("http://127.0.0.1:" + Port + "/");
			http.Start();
			_ = Serve();
		}

		public void Dispose() => http.Close();

		public static byte[] Png(byte pixel) => new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a,
			0, 0, 0, 1, (byte)'I', (byte)'D', (byte)'A', (byte)'T', pixel, 0, 0, 0, 0 };

		private async Task Serve()
		{
			while (http.IsListening)
			{
				HttpListenerContext context;
				try { context = await http.GetContextAsync(); }
				catch (Exception) { return; }
				MemoryStream body = new MemoryStream();
				await context.Request.InputStream.CopyToAsync(body);
				(int status, byte[] answer) = Answer(context.Request.HttpMethod, context.Request.RawUrl, body.ToArray());
				context.Response.StatusCode = status;
				if (status == 302)
					context.Response.RedirectLocation = "http://127.0.0.1:" + Port + "/elsewhere";
				context.Response.Close(answer, false);
			}
		}

		private (int, byte[]) Answer(string method, string url, byte[] body)
		{
			Asked.Add(method + " " + url);
			Meanwhile?.Invoke(Encoding.UTF8.GetString(body));
			(int, byte[]) Say(int status, string json) => (status, Encoding.UTF8.GetBytes(json));
			JsonObject Sent() => JsonNode.Parse(body).AsObject();
			if (Always is (int status, string text))
				return Say(status, text);
			if (FailAt >= 0 && FailAt-- == 0)
				return Say(500, "{\"message\":\"No\"}");
			if (url == "/api/extensions")
				return Say(200, new JsonObject { ["extensions"] = Installed
					? new JsonArray(new JsonObject { ["id"] = "sanctum-bridge", ["enabled"] = On }) : new JsonArray() }.ToJsonString());
			if (url == "/api/extensions/sanctum-bridge/rpc")
			{
				if (!Installed || !On)
					return Say(403, "{\"message\":\"That plugin is off\"}");
				JsonObject call = Sent(), about = call["params"].AsObject();
				string key = (string)about["key"];
				if ((string)call["method"] == "storage.set")
				{
					Storage[key] = about["value"]?.DeepClone();
					return Say(200, "{\"value\":true}");
				}
				return Say(200, new JsonObject { ["value"] = Storage[key]?.DeepClone() }.ToJsonString());
			}
			if (url == "/api/characters")
			{
				string id = "card-" + Cards.Count;
				Cards[id] = Sent()["card"].DeepClone().AsObject();
				Pictures[id] = Png(0);
				return Say(201, new JsonObject { ["id"] = id }.ToJsonString());
			}
			if (url == "/api/lorebooks")
			{
				string id = "book-" + Books.Count;
				Books[id] = Sent()["book"].DeepClone().AsObject();
				return Say(201, new JsonObject { ["id"] = id, ["book"] = Books[id].DeepClone() }.ToJsonString());
			}
			string[] path = url.Split('/');
			if (path[2].Contains("?q="))
			{
				bool personas = path[2].StartsWith("personas");
				string term = Uri.UnescapeDataString(path[2].Split("?q=")[1]).Trim('"').ToLowerInvariant();
				return Say(200, new JsonArray(Cards.Where(c => Personas.Contains(c.Key) == personas
					&& c.Value.ToJsonString().ToLowerInvariant().Contains(term)).Select(c => (JsonNode)c.Key).ToArray()).ToJsonString());
			}
			if (path[2] == "lorebooks")
			{
				if (!Books.ContainsKey(path[3]))
					return Say(404, "{\"message\":\"Lorebook not found\"}");
				if (method == "PUT")
					Books[path[3]] = Sent();
				return Say(200, Books[path[3]].ToJsonString());
			}
			if (path.Length < 4 || !Cards.ContainsKey(path[3]) || Personas.Contains(path[3]) != (path[2] == "personas"))
				return Say(404, "{\"message\":\"Card not found\"}");
			if (path.Length > 5 && path[4] == "assets")
			{
				Assets[path[3] + "/" + string.Join('/', path.Skip(5))] = body;
				return Say(200, "{\"ok\":true}");
			}
			bool picture = path.Length == 5;
			if (method == "PUT")
			{
				if (picture) Pictures[path[3]] = body;
				else Cards[path[3]] = Sent();
				return Say(200, "{}");
			}
			return picture ? (200, Pictures[path[3]])
				: Say(200, new JsonObject { ["card"] = Cards[path[3]].DeepClone() }.ToJsonString());
		}
	}

	public sealed partial class BridgeTests : IDisposable
	{
		private const string Pawn = "rw-0123456789abcdef";
		private readonly FakeSanctum sanctum = new FakeSanctum();

		public void Dispose() => sanctum.Dispose();

		private static CardParts Vera(string age = "34", byte? picture = 1)
		{
			CardParts parts = new CardParts { Picture = picture == null ? null : FakeSanctum.Png(picture.Value) };
			parts.AddLabel("name", "Vera");
			parts.AddField("age", age);
			return parts;
		}

		private Task<Sent> Send(CardParts parts, Existing existing = Existing.Ask, LogEvents log = null) =>
			Bridge.Send(sanctum.Port, parts, log, Pawn, "New Hope", existing);

		private string Age(string id) => (string)sanctum.Cards[id]["data"]["extensions"]["sanctum"]["fields"]["age"];

		[Fact]
		public async Task MakesACardAndRemembersIt()
		{
			Sent sent = await Send(Vera());
			Assert.Equal(Outcome.Created, sent.Outcome);
			Assert.Equal(FakeSanctum.Png(1), sanctum.Pictures["card-0"]);
			Assert.Equal("card-0", (string)sanctum.Storage["sent"][Pawn]["card"]);
			Assert.Equal("Vera", (string)sanctum.Storage["sent"][Pawn]["name"]);
			Assert.Equal("New Hope", (string)sanctum.Storage["sent"][Pawn]["colony"]);
			Assert.InRange((long)sanctum.Storage["sent"][Pawn]["at"], DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - 60000,
				DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
			JsonObject marks = sanctum.Storage["marks:card-0"].AsObject();
			Assert.Equal(new[] { "name", "field.age" }, marks["parts"].AsObject().Select(m => m.Key));
			Assert.Equal(CardParts.PictureMark(FakeSanctum.Png(1)), (string)marks["picture"]);
		}

		[Fact]
		public async Task AsksBeforeItChangesACard()
		{
			await Send(Vera());
			sanctum.Asked.Clear();
			Sent sent = await Send(Vera("35", 2));
			Assert.Equal(Outcome.Exists, sent.Outcome);
			Assert.Equal("Vera", sent.Name);
			Assert.Equal(2, sanctum.Asked.Count);
			Assert.Equal("34", Age("card-0"));

			CardParts renamed = Vera("35", 2);
			renamed.AddLabel("name", "Vera Smith");
			Assert.Equal(Outcome.Updated, (await Send(renamed, Existing.Update)).Outcome);
			Assert.Equal("Vera Smith", (string)sanctum.Cards["card-0"]["data"]["name"]);
			Assert.Equal("Vera Smith", (string)sanctum.Storage["sent"][Pawn]["name"]);
			Assert.Equal("35", Age("card-0"));
			Assert.Equal(FakeSanctum.Png(2), sanctum.Pictures["card-0"]);

			Assert.Equal(Outcome.Created, (await Send(Vera("36"), Existing.New)).Outcome);
			Assert.Equal("35", Age("card-0"));
			Assert.Equal("36", Age("card-1"));
			Assert.Equal("card-1", (string)sanctum.Storage["sent"][Pawn]["card"]);
			Assert.Null(sanctum.Storage["marks:card-0"]);
			Assert.NotNull(sanctum.Storage["marks:card-1"]);
		}

		[Fact]
		public async Task SavesNothingWhenThereIsNoNews()
		{
			await Send(Vera());
			sanctum.Asked.Clear();
			Assert.Empty((await Send(Vera(), Existing.Update)).Kept);
			Assert.DoesNotContain(sanctum.Asked, a => a.StartsWith("PUT"));
		}

		private JsonArray Assets(string id) => sanctum.Cards[id]["data"]["assets"] as JsonArray;

		[Fact]
		public async Task KeepsAPictureChosenInSanctumAndPutsThePortraitBesideIt()
		{
			const string file = "card-0/assets/x_alt/images/sanctum-bridge.png";
			Assert.False((await Send(Vera())).Beside);
			Assert.Null(Assets("card-0"));
			sanctum.Pictures["card-0"] = FakeSanctum.Png(9);
			Sent sent = await Send(Vera(), Existing.Update);
			Assert.True(sent.Beside);
			Assert.Empty(sent.Kept);
			Assert.Equal(FakeSanctum.Png(1), sanctum.Assets[file]);
			JsonNode image = Assert.Single(Assets("card-0"));
			Assert.Equal(("x_alt", "RimWorld", "png", "embeded://assets/x_alt/images/sanctum-bridge.png"),
				((string)image["type"], (string)image["name"], (string)image["ext"], (string)image["uri"]));

			sanctum.Asked.Clear();
			Assert.False((await Send(Vera(), Existing.Update)).Beside);
			Assert.DoesNotContain(sanctum.Asked, a => a.StartsWith("PUT"));

			Assert.True((await Send(Vera(picture: 2), Existing.Update)).Beside);
			Assert.Equal(FakeSanctum.Png(2), sanctum.Assets[file]);
			Assert.Single(Assets("card-0"));
			Assert.Equal(FakeSanctum.Png(9), sanctum.Pictures["card-0"]);

			// Back to the game's own picture: both follow the game.
			sanctum.Pictures["card-0"] = FakeSanctum.Png(1);
			await Send(Vera(picture: 3), Existing.Update);
			Assert.Equal(FakeSanctum.Png(3), sanctum.Pictures["card-0"]);
			Assert.Equal(FakeSanctum.Png(3), sanctum.Assets[file]);
		}

		[Fact]
		public async Task AnImageTheReaderPutThereStays()
		{
			await Send(Vera());
			sanctum.Pictures["card-0"] = FakeSanctum.Png(9);
			sanctum.Cards["card-0"]["data"]["assets"] = new JsonArray(new JsonObject
				{ ["type"] = "x_alt", ["name"] = "rimworld ", ["uri"] = "embeded://assets/x_alt/images/mine.png", ["ext"] = "png" });
			Assert.Equal(new[] { "picture" }, (await Send(Vera(picture: 2), Existing.Update)).Kept);
			Assert.Equal("embeded://assets/x_alt/images/mine.png", (string)Assert.Single(Assets("card-0"))["uri"]);
			Assert.Empty(sanctum.Assets);

			// A portrait that was taken off doesn't come back, not even a new one.
			sanctum.Cards["card-0"]["data"]["assets"] = new JsonArray();
			await Send(Vera(picture: 2), Existing.Update);
			Assert.Single(Assets("card-0"));
			sanctum.Cards["card-0"]["data"]["assets"] = new JsonArray();
			await Send(Vera(picture: 2), Existing.Update);
			Assert.Empty(Assets("card-0"));
			Sent sent = await Send(Vera(picture: 3), Existing.Update);
			Assert.Equal((false, "picture"), (sent.Beside, string.Join(' ', sent.Kept)));
			Assert.Empty(Assets("card-0"));
		}

		[Fact]
		public async Task AnOlderPictureChosenInSanctumStays()
		{
			await Send(Vera());
			await Send(Vera(picture: 2), Existing.Update);
			sanctum.Pictures["card-0"] = FakeSanctum.Png(1);
			Assert.True((await Send(Vera(picture: 3), Existing.Update)).Beside);
			Assert.Equal(FakeSanctum.Png(1), sanctum.Pictures["card-0"]);
		}

		/// <summary>Sanctum stops, or the plugin is turned off, at any point of an update.</summary>
		[Fact]
		public async Task AnUpdateThatStopsHalfwayIsMadeUpForLater()
		{
			int steps = 0;
			for (bool failed = true; failed; steps++)
			{
				sanctum.Cards.Clear();
				sanctum.Storage.Clear();
				await Send(Vera());
				sanctum.FailAt = steps;
				failed = await Record.ExceptionAsync(() => Send(Vera("35", 2), Existing.Update)) != null;
				sanctum.FailAt = -1;
				Assert.Empty((await Send(Vera("36", 3), Existing.Update)).Kept);
				Assert.Equal("36", Age("card-0"));
				Assert.Equal(FakeSanctum.Png(3), sanctum.Pictures["card-0"]);
				Assert.Single(sanctum.Cards);
			}
			Assert.InRange(steps, 10, 20);
		}

		/// <summary>Once the card is linked, a failure doesn't lead to a second card.</summary>
		[Fact]
		public async Task ANewCardThatStopsHalfwayIsMadeUpForLater()
		{
			int steps = 0;
			for (bool failed = true; failed; steps++)
			{
				sanctum.Cards.Clear();
				sanctum.Storage.Clear();
				sanctum.FailAt = steps;
				failed = await Record.ExceptionAsync(() => Send(Vera())) != null;
				sanctum.FailAt = -1;
				bool linked = sanctum.Storage.ContainsKey("sent");
				Sent sent = await Send(Vera("36", 3), Existing.Update);
				string id = (string)sanctum.Storage["sent"][Pawn]["card"];
				Assert.Equal(linked ? Outcome.Updated : Outcome.Created, sent.Outcome);
				Assert.InRange(sanctum.Cards.Count, 1, linked ? 1 : 2);
				Assert.Equal("36", Age(id));
				Assert.Empty(sent.Kept);
				Assert.Equal(FakeSanctum.Png(3), sanctum.Pictures[id]);
			}
			Assert.InRange(steps, 9, 20);
		}

		/// <summary>The old card stays linked until the new one is, and still knows what was sent to it.</summary>
		[Fact]
		public async Task ASecondCardThatStopsHalfwayLeavesTheFirstAsItWas()
		{
			int steps = 0;
			for (bool failed = true; failed; steps++)
			{
				sanctum.Cards.Clear();
				sanctum.Storage.Clear();
				await Send(Vera());
				sanctum.Cards["card-0"]["data"]["nickname"] = "Vee";
				sanctum.FailAt = steps;
				failed = await Record.ExceptionAsync(() => Send(Vera("35", 2), Existing.New)) != null;
				sanctum.FailAt = -1;
				CardParts next = Vera("36", 3);
				next.AddLabel("nickname", "Doc");
				Sent sent = await Send(next, Existing.Update);
				string id = (string)sanctum.Storage["sent"][Pawn]["card"];
				Assert.Equal(id == "card-0" ? new[] { "nickname" } : Array.Empty<string>(), sent.Kept);
				Assert.Equal("36", Age(id));
				Assert.Equal(FakeSanctum.Png(3), sanctum.Pictures[id]);
			}
			Assert.InRange(steps, 9, 20);
		}

		[Fact]
		public async Task ALaterPortraitReplacesTheStandIn()
		{
			await Send(Vera(picture: null));
			Assert.Equal(FakeSanctum.Png(0), sanctum.Pictures["card-0"]);
			Assert.Empty((await Send(Vera(picture: null), Existing.Update)).Kept);
			Assert.Empty((await Send(Vera(), Existing.Update)).Kept);
			Assert.Equal(FakeSanctum.Png(1), sanctum.Pictures["card-0"]);
		}

		[Fact]
		public async Task ADeletedCardIsMadeAnew()
		{
			await Send(Vera());
			sanctum.Cards.Clear();
			sanctum.Cards["other"] = new JsonObject();
			Assert.Equal(Outcome.Created, (await Send(Vera())).Outcome);
		}

		[Theory]
		[InlineData("../settings")]
		[InlineData("card-9/image")]
		[InlineData("card-9?x")]
		[InlineData("")]
		public async Task ALinkCanOnlyLeadToACard(string id)
		{
			sanctum.Storage["sent"] = new JsonObject { [Pawn] = new JsonObject { ["card"] = id } };
			Assert.Equal(Outcome.Created, (await Send(Vera())).Outcome);
			Assert.DoesNotContain(sanctum.Asked, a => id.Length > 0 && a.Contains(id));
		}

		[Theory]
		[InlineData(false, false, Problem.NoPlugin)]
		[InlineData(true, false, Problem.PluginOff)]
		public async Task SendsNothingWithoutThePlugin(bool installed, bool on, object problem)
		{
			(sanctum.Installed, sanctum.On) = (installed, on);
			SanctumException e = await Assert.ThrowsAsync<SanctumException>(() => Send(Vera()));
			Assert.Equal(problem, e.Problem);
			Assert.Equal(new[] { "POST /api/extensions/sanctum-bridge/rpc", "GET /api/extensions" }, sanctum.Asked);
		}

		[Theory]
		[InlineData(200, "<html>")]
		[InlineData(200, "[]")]
		[InlineData(200, "{}")]
		[InlineData(302, "")]
		[InlineData(404, "{\"message\":\"Not Found\"}")]
		[InlineData(403, "Forbidden")]
		[InlineData(500, "")]
		public async Task SendsNothingToSomethingElse(int status, string body)
		{
			sanctum.Always = (status, body);
			SanctumException e = await Assert.ThrowsAsync<SanctumException>(() => Send(Vera()));
			Assert.Equal(Problem.NotSanctum, e.Problem);
			Assert.DoesNotContain(sanctum.Asked, a => a.Contains("characters") || a.Contains("elsewhere"));
		}

		[Fact]
		public async Task SaysWhenNothingAnswers()
		{
			sanctum.Dispose();
			SanctumException e = await Assert.ThrowsAsync<SanctumException>(() => Bridge.Test(sanctum.Port));
			Assert.Equal(Problem.Unreachable, e.Problem);
		}
	}
}
