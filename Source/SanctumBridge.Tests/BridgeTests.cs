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
		public readonly Dictionary<string, byte[]> Pictures = new Dictionary<string, byte[]>();
		public readonly List<string> Asked = new List<string>();
		public bool Installed = true, On = true;
		/// <summary>When set, everything gets this answer instead.</summary>
		public (int status, string body)? Always;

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
				context.Response.OutputStream.Write(answer);
				context.Response.Close();
			}
		}

		private (int, byte[]) Answer(string method, string url, byte[] body)
		{
			Asked.Add(method + " " + url);
			(int, byte[]) Say(int status, string json) => (status, Encoding.UTF8.GetBytes(json));
			JsonObject Sent() => JsonNode.Parse(body).AsObject();
			if (Always is (int status, string text))
				return Say(status, text);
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
			string[] path = url.Split('/');
			if (path.Length < 4 || !Cards.ContainsKey(path[3]))
				return Say(404, "{\"message\":\"Card not found\"}");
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

	public sealed class BridgeTests : IDisposable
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

		private Task<Sent> Send(CardParts parts, Existing existing = Existing.Ask) =>
			Bridge.Send(sanctum.Port, parts, Pawn, "New Hope", existing);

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
			Assert.Equal(new[] { "name", "field.age", "picture" },
				sanctum.Storage["marks:" + Pawn].AsObject().Select(m => m.Key));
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

			Assert.Equal(Outcome.Updated, (await Send(Vera("35", 2), Existing.Update)).Outcome);
			Assert.Equal("35", Age("card-0"));
			Assert.Equal(FakeSanctum.Png(2), sanctum.Pictures["card-0"]);

			Assert.Equal(Outcome.Created, (await Send(Vera("36"), Existing.New)).Outcome);
			Assert.Equal("35", Age("card-0"));
			Assert.Equal("36", Age("card-1"));
			Assert.Equal("card-1", (string)sanctum.Storage["sent"][Pawn]["card"]);
		}

		[Fact]
		public async Task SavesNothingWhenThereIsNoNews()
		{
			await Send(Vera());
			sanctum.Asked.Clear();
			Assert.Empty((await Send(Vera(), Existing.Update)).Kept);
			Assert.DoesNotContain(sanctum.Asked, a => a.StartsWith("PUT"));
		}

		[Fact]
		public async Task KeepsAPictureChosenInSanctum()
		{
			await Send(Vera());
			sanctum.Pictures["card-0"] = FakeSanctum.Png(9);
			Assert.Empty((await Send(Vera(), Existing.Update)).Kept);
			Assert.Equal(new[] { "picture" }, (await Send(Vera(picture: 2), Existing.Update)).Kept);
			Assert.Equal(FakeSanctum.Png(9), sanctum.Pictures["card-0"]);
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
