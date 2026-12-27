using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace B3RHub.Core;

public sealed class RhythmEngine : IDisposable
{
	private const string EngineName = "RhythmEngine.exe";

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
	};

	private readonly object _gate = new object();

	private Process? _process;

	private bool _disposed;

	public static string DataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "B3RHub", "rhythm");

	public event Action<RhythmStatus>? StatusChanged;

	public event Action<bool[]>? HeldChanged;

	public event Action<string>? Logged;

	public event Action<string>? Stopped;

	public void Start()
	{
		lock (_gate)
		{
			if (_disposed)
			{
				return;
			}
			Process process = _process;
			if (process != null && !process.HasExited)
			{
				return;
			}
			string text = null;
			try
			{
				string text2 = Unpack();
				if (text2 == null)
				{
					text = "This build has no rhythm engine. Run build.bat once, then open b3r Hub again.";
				}
				else
				{
					Launch(text2);
				}
			}
			catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException || ex is Win32Exception || ex is InvalidOperationException) ? true : false)
			{
				text = "The rhythm engine couldn't start: " + ex.Message;
			}
			if (text != null)
			{
				Stopped?.Invoke(text);
			}
		}
	}

	private void Launch(string path)
	{
		Directory.CreateDirectory(DataFolder);
		ProcessStartInfo processStartInfo = new ProcessStartInfo(path)
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
			StandardOutputEncoding = Encoding.UTF8
		};
		processStartInfo.ArgumentList.Add("--data");
		processStartInfo.ArgumentList.Add(DataFolder);
		Process process = new Process
		{
			StartInfo = processStartInfo
		};
		process.Start();
		_process = process;
		Thread thread = new Thread(() =>
		{
			Read(process);
		});
		thread.IsBackground = true;
		thread.Name = "Rhythm engine";
		thread.Start();
	}

	private static string? Unpack()
	{
		using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("RhythmEngine.exe");
		if (stream == null)
		{
			return null;
		}
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "B3RHub", "engine", "RhythmEngine.exe");
		byte[] array = SHA256.HashData(stream);
		if (File.Exists(text))
		{
			using FileStream source = File.OpenRead(text);
			if (((ReadOnlySpan<byte>)SHA256.HashData(source).AsSpan()).SequenceEqual((ReadOnlySpan<byte>)array))
			{
				return text;
			}
		}
		stream.Position = 0L;
		Directory.CreateDirectory(Path.GetDirectoryName(text));
		using FileStream destination = File.Create(text);
		stream.CopyTo(destination);
		return text;
	}

	public void Send(string command)
	{
		Write(new Dictionary<string, object> { ["cmd"] = command });
	}

	public void Change(Dictionary<string, object> changes)
	{
		Write(new Dictionary<string, object>
		{
			["cmd"] = "set",
			["changes"] = changes
		});
	}

	private void Write(Dictionary<string, object> message)
	{
		lock (_gate)
		{
			if (_process == null)
			{
				return;
			}
			try
			{
				_process.StandardInput.Write(JsonSerializer.Serialize(message) + "\n");
				_process.StandardInput.Flush();
			}
			catch (Exception ex) when ((ex is IOException || ex is InvalidOperationException) ? true : false)
			{
			}
		}
	}

	private void Read(Process process)
	{
		string obj = "";
		try
		{
			while (true)
			{
				string text = process.StandardOutput.ReadLine();
				if (text == null)
				{
					break;
				}
				try
				{
					using JsonDocument jsonDocument = JsonDocument.Parse(text);
					JsonElement rootElement = jsonDocument.RootElement;
					switch (rootElement.GetProperty("type").GetString())
					{
					case "status":
					{
						RhythmStatus rhythmStatus = rootElement.Deserialize<RhythmStatus>(Json);
						if ((object)rhythmStatus != null)
						{
							StatusChanged?.Invoke(rhythmStatus);
						}
						break;
					}
					case "held":
					{
						bool[] array = rootElement.GetProperty("held").Deserialize<bool[]>();
						if (array != null)
						{
							HeldChanged?.Invoke(array);
						}
						break;
					}
					case "log":
						Logged?.Invoke(rootElement.GetProperty("text").GetString() ?? "");
						break;
					case "error":
						obj = rootElement.GetProperty("text").GetString() ?? "";
						break;
					}
				}
				catch (Exception ex) when ((ex is JsonException || ex is KeyNotFoundException || ex is InvalidOperationException) ? true : false)
				{
				}
			}
		}
		catch (Exception ex2) when ((ex2 is IOException || ex2 is ObjectDisposedException || ex2 is InvalidOperationException) ? true : false)
		{
		}
		Stopped?.Invoke(obj);
	}

	public void Dispose()
	{
		Send("quit");
		lock (_gate)
		{
			_disposed = true;
			if (_process == null)
			{
				return;
			}
			try
			{
				if (!_process.WaitForExit(3000))
				{
					_process.Kill(entireProcessTree: true);
				}
			}
			catch (Exception ex) when ((ex is InvalidOperationException || ex is Win32Exception) ? true : false)
			{
			}
		}
	}
}
