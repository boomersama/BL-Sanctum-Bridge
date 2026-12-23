using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace SanctumBridge
{
	/// <summary>
	/// The pawn as the game draws it in portraits: facing the player, standing, dressed, with
	/// nothing behind it. Cut to the pawn with a small margin, in the 2:3 shape of a card.
	/// </summary>
	public class PawnPicture
	{
		private const int RenderWidth = 800;
		private const int RenderHeight = 1200;
		/// <summary>Wide enough for the largest bodies and hats; the cut takes care of the rest.</summary>
		private const float Zoom = 0.8f;
		private const float Margin = 0.06f;

		private readonly int width;
		private readonly int height;
		/// <summary>RGBA, top row first.</summary>
		private readonly byte[] pixels;

		private PawnPicture(int width, int height, byte[] pixels)
		{
			this.width = width;
			this.height = height;
			this.pixels = pixels;
		}

		/// <summary>Draws the pawn and reads it back. Main thread only. Null when nothing was drawn.</summary>
		public static PawnPicture Take(Pawn pawn)
		{
			RenderTexture target = RenderTexture.GetTemporary(RenderWidth, RenderHeight, 24);
			Texture2D copy = null;
			try
			{
				Find.PawnCacheRenderer.RenderPawn(pawn, target, Vector3.zero, Zoom, 0f, Rot4.South,
					renderHead: pawn.health.hediffSet.HasHead, portrait: true);
				copy = target.CreateTexture2D();
				return Cut(copy.GetPixels32());
			}
			catch (Exception e)
			{
				// A card without a picture is better than none.
				Log.Warning("[BL] Sanctum Bridge: could not take the pawn's picture: " + e);
				return null;
			}
			finally
			{
				if (copy != null)
					UnityEngine.Object.Destroy(copy);
				RenderTexture.ReleaseTemporary(target);
			}
		}

		private static PawnPicture Cut(Color32[] source)
		{
			int left = RenderWidth, right = -1, bottom = RenderHeight, top = -1;
			for (int y = 0; y < RenderHeight; y++)
				for (int x = 0, i = y * RenderWidth; x < RenderWidth; x++, i++)
				{
					if (source[i].a < 8)
						continue;
					if (x < left) left = x;
					if (x > right) right = x;
					if (y < bottom) bottom = y;
					if (y > top) top = y;
				}
			if (right < 0)
				return null;

			float room = 1f + 2f * Margin;
			float h = Mathf.Max((top - bottom + 1) * room, (right - left + 1) * room * 1.5f);
			int height = Mathf.CeilToInt(h / 3f) * 3;
			int width = height / 3 * 2;
			int fromX = (left + right + 1 - width) / 2;
			int fromY = (bottom + top + 1 - height) / 2;

			byte[] pixels = new byte[width * height * 4];
			for (int y = 0; y < height; y++)
			{
				// The game's rows start at the bottom, a PNG's at the top.
				int sy = fromY + height - 1 - y;
				if (sy < 0 || sy >= RenderHeight)
					continue;
				for (int x = 0; x < width; x++)
				{
					int sx = fromX + x;
					if (sx < 0 || sx >= RenderWidth)
						continue;
					Color32 c = source[sy * RenderWidth + sx];
					if (c.a == 0)
						continue;
					int o = (y * width + x) * 4;
					// Soft edges were blended with black; this takes the black out again.
					pixels[o] = Straight(c.r, c.a);
					pixels[o + 1] = Straight(c.g, c.a);
					pixels[o + 2] = Straight(c.b, c.a);
					pixels[o + 3] = c.a;
				}
			}
			return new PawnPicture(width, height, pixels);
		}

		private static byte Straight(byte value, byte alpha) =>
			alpha == 255 ? value : (byte)Math.Min(255, value * 255 / alpha);

		/// <summary>The picture as a PNG file. Works on any thread.</summary>
		public byte[] ToPng()
		{
			using (MemoryStream png = new MemoryStream())
			{
				png.Write(new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a });
				byte[] head = new byte[13];
				BinaryPrimitives.WriteInt32BigEndian(head, width);
				BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), height);
				head[8] = 8; // bits per channel
				head[9] = 6; // RGBA
				Chunk(png, "IHDR", head);
				using (MemoryStream packed = new MemoryStream())
				{
					using (ZLibStream zip = new ZLibStream(packed, CompressionLevel.Optimal, true))
						for (int y = 0; y < height; y++)
						{
							zip.WriteByte(0); // no filter
							zip.Write(pixels, y * width * 4, width * 4);
						}
					Chunk(png, "IDAT", packed.ToArray());
				}
				Chunk(png, "IEND", Array.Empty<byte>());
				return png.ToArray();
			}
		}

		private static void Chunk(Stream png, string type, byte[] data)
		{
			byte[] body = new byte[4 + data.Length];
			Encoding.ASCII.GetBytes(type, 0, 4, body, 0);
			data.CopyTo(body, 4);
			byte[] number = new byte[4];
			BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
			png.Write(number);
			png.Write(body);
			BinaryPrimitives.WriteUInt32BigEndian(number, Crc(body));
			png.Write(number);
		}

		private static uint Crc(byte[] data)
		{
			uint crc = 0xffffffff;
			foreach (byte b in data)
			{
				crc ^= b;
				for (int k = 0; k < 8; k++)
					crc = (crc & 1) != 0 ? 0xedb88320 ^ (crc >> 1) : crc >> 1;
			}
			return ~crc;
		}
	}
}
