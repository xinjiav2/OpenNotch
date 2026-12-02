using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using QRCoder;
namespace OpenNotch.Services;
internal sealed class PhoneTransfer : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate=new(1);
    private WebApplication? _app;
    private CancellationTokenSource? _expiry;
    internal event Action? Expired;
    internal async Task<(string Link,BitmapSource Qr)> StartAsync(IEnumerable<string> paths, IPAddress? requestedAddress=null)
    {
        var files=paths.Where(File.Exists).Take(12).ToArray();
        if(files.Length==0) throw new InvalidOperationException("Add at least one available file.");
        var ip=requestedAddress??FindLan()??throw new InvalidOperationException("No private IPv4 Wi-Fi or Ethernet address found.");
        var token=Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        string route="/s/"+token;
        var html=new StringBuilder("<!doctype html><html lang=en><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'><title>OpenNotch files</title><style>body{background:#151820;color:#fff;font:18px system-ui;max-width:32rem;margin:2rem auto;padding:0 1rem}a{color:#a6d8ff;overflow-wrap:anywhere}li{padding:.65rem}</style><h1>OpenNotch files</h1><ul>");
        for(int i=0;i<files.Length;i++) html.Append($"<li><a href='{route}/{i}'>{WebUtility.HtmlEncode(Path.GetFileName(files[i]))}</a></li>");
        html.Append("</ul></html>");
        await _gate.WaitAsync();
        try
        {
            await StopCoreAsync();
            var builder=WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args=[] });
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(options=>
            {
                options.AddServerHeader=false; options.Listen(ip,0);
                options.Limits.MaxConcurrentConnections=16;
                options.Limits.RequestHeadersTimeout=TimeSpan.FromSeconds(10);
                options.Limits.MaxRequestBodySize=0;
            });
            var app=builder.Build();
            app.Use(async (context,next)=>
            {
                context.Response.Headers.CacheControl="no-store";
                context.Response.Headers["X-Content-Type-Options"]="nosniff";
                context.Response.Headers["Referrer-Policy"]="no-referrer";
                await next(context);
            });
            app.MapGet(route,()=>Results.Content(html.ToString(),"text/html; charset=utf-8"));
            app.MapGet(route+"/{id:int}", (int id) =>
            {
                if(id<0||id>=files.Length) return Results.NotFound();
                try
                {
                    var stream=new FileStream(files[id],FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.Asynchronous|FileOptions.SequentialScan);
                    return Results.File(stream,"application/octet-stream",Path.GetFileName(files[id]),enableRangeProcessing:true);
                }
                catch(IOException) { return Results.NotFound(); }
                catch(UnauthorizedAccessException) { return Results.NotFound(); }
            });
            try
            {
                await app.StartAsync();
                var address=app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
                var link=address+route;
                using var generator=new QRCodeGenerator(); using var bits=generator.CreateQrCode(link,QRCodeGenerator.ECCLevel.M);
                using var png=new PngByteQRCode(bits);
                var image=Images.Decode(new MemoryStream(png.GetGraphic(5)));
                _app=app; _expiry=new CancellationTokenSource(); _=ExpireAsync(_expiry.Token);
                return (link,image);
            }
            catch { await app.DisposeAsync(); throw; }
        }
        finally { _gate.Release(); }
    }
    private async Task ExpireAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(10),token); await _gate.WaitAsync(token);
            try { if(!token.IsCancellationRequested) { await StopCoreAsync(); Expired?.Invoke(); } }
            finally { _gate.Release(); }
        }
        catch(OperationCanceledException) { }
    }
    internal async Task StopAsync()
    {
        await _gate.WaitAsync(); try { await StopCoreAsync(); } finally { _gate.Release(); }
    }
    private async Task StopCoreAsync()
    {
        _expiry?.Cancel(); _expiry?.Dispose(); _expiry=null;
        var app=_app; _app=null;
        if(app is null) return;
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try { await app.StopAsync(deadline.Token); }
        catch(OperationCanceledException) { }
        finally { await app.DisposeAsync(); }
    }
    private static IPAddress? FindLan() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n=>n.OperationalStatus==OperationalStatus.Up && n.NetworkInterfaceType is NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.Ethernet)
        .OrderByDescending(n=>n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211)
        .Select(n=>n.GetIPProperties()).Where(p=>p.GatewayAddresses.Any(g=>g.Address.AddressFamily==AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
        .SelectMany(p=>p.UnicastAddresses).Select(a=>a.Address).FirstOrDefault(a=>
        {
            if(a.AddressFamily!=AddressFamily.InterNetwork) return false;
            byte[] b=a.GetAddressBytes(); return b[0]==10 || b[0]==192 && b[1]==168 || b[0]==172 && b[1]>=16 && b[1]<=31;
        });
    public async ValueTask DisposeAsync() => await StopAsync();
}