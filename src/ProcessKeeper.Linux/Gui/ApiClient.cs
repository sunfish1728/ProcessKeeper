using ProcessKeeper.Web;
using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace ProcessKeeper.Linux.Gui;

internal sealed class ApiClient
{
	private readonly string _dataDir;

	private HttpClient? _http;

	public DaemonInfo? Info { get; private set; }

	public bool Connected => _http != null;

	public static JsonSerializerOptions J => WebServer.ApiJson;

	public ApiClient(string dataDir)
	{
		_dataDir = dataDir;
	}

	public bool Connect()
	{
		Info = DaemonInfo.Load(_dataDir);
		_http?.Dispose();
		_http = null;
		if (Info == null)
		{
			return false;
		}
		string uriString = Info.Url.Replace("://0.0.0.0", "://127.0.0.1");
		_http = new HttpClient
		{
			BaseAddress = new Uri(uriString),
			Timeout = TimeSpan.FromSeconds(10.0)
		};
		_http.DefaultRequestHeaders.Add("X-PK", "gui");
		_http.DefaultRequestHeaders.Add("X-PK-Token", Info.Token);
		return true;
	}

	public void Disconnect()
	{
		_http?.Dispose();
		_http = null;
	}

	public async Task<JsonNode?> Send(HttpMethod method, string url, object? body = null, string? rawBody = null)
	{
		if (_http == null)
		{
			throw new ApiException("尚未連線到背景管理器");
		}
		HttpRequestMessage httpRequestMessage = new HttpRequestMessage(method, url);
		if (body != null)
		{
			httpRequestMessage.Content = JsonContent.Create(body, null, J);
		}
		else if (rawBody != null)
		{
			httpRequestMessage.Content = new StringContent(rawBody, Encoding.UTF8, "text/plain");
		}
		HttpResponseMessage resp;
		try
		{
			resp = await _http.SendAsync(httpRequestMessage);
		}
		catch (Exception ex) when (((ex is HttpRequestException || ex is TaskCanceledException) ? 1 : 0) != 0)
		{
			Disconnect();
			throw new ApiException("與背景管理器的連線中斷");
		}
		string text = await resp.Content.ReadAsStringAsync();
		JsonNode jsonNode = null;
		try
		{
			jsonNode = ((text.Length > 0) ? JsonNode.Parse(text) : null);
		}
		catch
		{
		}
		if (!resp.IsSuccessStatusCode)
		{
			throw new ApiException(jsonNode?["error"]?.GetValue<string>() ?? $"HTTP {resp.StatusCode}");
		}
		return jsonNode;
	}

	public async Task<T> Get<T>(string url)
	{
		return (await Send(HttpMethod.Get, url)).Deserialize<T>(J);
	}

	public Task<JsonNode?> Post(string url, object? body = null)
	{
		return Send(HttpMethod.Post, url, body);
	}

	public async Task<string> GetText(string url)
	{
		if (_http == null)
		{
			throw new ApiException("尚未連線到背景管理器");
		}
		HttpResponseMessage httpResponseMessage = await _http.GetAsync(url);
		if (!httpResponseMessage.IsSuccessStatusCode)
		{
			throw new ApiException($"HTTP {httpResponseMessage.StatusCode}");
		}
		return await httpResponseMessage.Content.ReadAsStringAsync();
	}
}
