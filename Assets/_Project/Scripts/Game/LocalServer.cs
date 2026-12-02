using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace OneMoreBite.Game
{
    /// <summary>
    /// Tiny HTTP server on 127.0.0.1 only (not reachable from the network).
    ///   /overlay/wins    — transparent «Топ побед» page (TikTok LIVE Studio link source)
    ///   /overlay/donors  — transparent «Топ дарителей» page
    ///   /overlay/*       — css / js / fonts from StreamingAssets/overlay
    ///   /api/wins, /api/donors — live JSON the pages poll every second
    /// Stage 6 adds the TikFinity routes here; game logic stays in GameManager / EffectEngine.
    /// </summary>
    public class LocalServer
    {
        public const int DefaultPort = 47821;
        public static int Port => PlayerPrefs.GetInt("omb_port", DefaultPort);

        public int BoundPort { get; private set; }
        public bool Running => listener != null;
        public string LastError { get; private set; }
        public string BaseUrl => $"http://127.0.0.1:{BoundPort}";
        public string WinsUrl => BaseUrl + "/overlay/wins";
        public string DonorsUrl => BaseUrl + "/overlay/donors";

        TcpListener listener;
        Thread thread;
        volatile bool stopping;
        string overlayRoot;
        long requests;
        public long Requests => Interlocked.Read(ref requests);

        public void Start(int port)
        {
            overlayRoot = Path.Combine(Application.streamingAssetsPath, "overlay");
            // try the configured port, then a few neighbours if something else already uses it
            for (int p = port; p < port + 10; p++)
            {
                try
                {
                    var l = new TcpListener(IPAddress.Loopback, p);
                    l.Start();
                    listener = l;
                    BoundPort = p;
                    break;
                }
                catch (Exception e) { LastError = $"порт {p}: {e.Message}"; }
            }
            if (listener == null) { Debug.LogWarning("[OMB] Overlay server could not start: " + LastError); return; }
            LastError = null;
            stopping = false;
            thread = new Thread(Loop) { IsBackground = true, Name = "OMB LocalServer" };
            thread.Start();
            Debug.Log($"[OMB] Overlay server: {BaseUrl}");
        }

        public void Stop()
        {
            stopping = true;
            try { listener?.Stop(); } catch { }
            listener = null;
        }

        void Loop()
        {
            while (!stopping)
            {
                TcpClient client;
                try { client = listener.AcceptTcpClient(); }
                catch { if (stopping) return; continue; }
                ThreadPool.QueueUserWorkItem(_ => Handle(client));
            }
        }

        void Handle(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = 3000;
                    var stream = client.GetStream();
                    var reader = new StreamReader(stream, Encoding.ASCII, false, 4096, true);
                    var requestLine = reader.ReadLine();
                    if (string.IsNullOrEmpty(requestLine)) return;
                    string line;
                    while (!string.IsNullOrEmpty(line = reader.ReadLine())) { } // skip headers
                    Interlocked.Increment(ref requests);

                    var parts = requestLine.Split(' ');
                    string method = parts[0], target = parts.Length > 1 ? parts[1] : "/";
                    string path = target.Split('?')[0];
                    if (method != "GET" && method != "HEAD") { Respond(stream, 405, "text/plain", Encoding.UTF8.GetBytes("Method Not Allowed")); return; }
                    Route(stream, Uri.UnescapeDataString(path));
                }
                catch (Exception) { /* client went away */ }
            }
        }

        void Route(Stream s, string path)
        {
            switch (path)
            {
                case "/api/wins": Respond(s, 200, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(StatsStore.Json("wins")), noStore: true); return;
                case "/api/donors": Respond(s, 200, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(StatsStore.Json("donors")), noStore: true); return;
                case "/overlay/wins": ServeFile(s, "wins.html"); return;
                case "/overlay/donors": ServeFile(s, "donors.html"); return;
                case "/":
                    var html = "<!doctype html><meta charset=utf-8><title>One More Bite</title><body style='font-family:sans-serif'>" +
                               "<h1>One More Bite</h1><p><a href='/overlay/wins'>/overlay/wins</a> — топ побед</p>" +
                               "<p><a href='/overlay/donors'>/overlay/donors</a> — топ дарителей</p></body>";
                    Respond(s, 200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(html)); return;
            }
            if (path.StartsWith("/overlay/")) { ServeFile(s, path.Substring("/overlay/".Length)); return; }
            Respond(s, 404, "text/plain", Encoding.UTF8.GetBytes("Not found"));
        }

        static readonly Dictionary<string, string> Types = new Dictionary<string, string>
        {
            { ".html", "text/html; charset=utf-8" }, { ".css", "text/css; charset=utf-8" }, { ".js", "text/javascript; charset=utf-8" },
            { ".ttf", "font/ttf" }, { ".png", "image/png" }, { ".svg", "image/svg+xml" }, { ".json", "application/json" },
        };

        void ServeFile(Stream s, string rel)
        {
            // no path traversal: only plain names / sub folders inside StreamingAssets/overlay
            if (rel.Contains("..") || rel.Contains(":") || rel.StartsWith("/") || rel.Contains("\\")) { Respond(s, 403, "text/plain", Encoding.UTF8.GetBytes("Forbidden")); return; }
            var full = Path.Combine(overlayRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full)) { Respond(s, 404, "text/plain", Encoding.UTF8.GetBytes("Not found")); return; }
            Types.TryGetValue(Path.GetExtension(full).ToLowerInvariant(), out var type);
            // fonts may be cached; pages, styles and scripts never, so a changed overlay shows up on the next load
            Respond(s, 200, type ?? "application/octet-stream", File.ReadAllBytes(full), noStore: !rel.EndsWith(".ttf"));
        }

        static void Respond(Stream s, int code, string type, byte[] body, bool noStore = false)
        {
            string status = code == 200 ? "OK" : code == 404 ? "Not Found" : code == 403 ? "Forbidden" : "Error";
            var head = $"HTTP/1.1 {code} {status}\r\nContent-Type: {type}\r\nContent-Length: {body.Length}\r\n" +
                       "Access-Control-Allow-Origin: *\r\n" +
                       (noStore ? "Cache-Control: no-store\r\n" : "Cache-Control: max-age=3600\r\n") +
                       "Connection: close\r\n\r\n";
            var hb = Encoding.ASCII.GetBytes(head);
            s.Write(hb, 0, hb.Length);
            s.Write(body, 0, body.Length);
            s.Flush();
        }
    }
}
