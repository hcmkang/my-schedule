// N03 서버와 데이터베이스 - 요청 받기
// 고객용과 직원용 문을 따로 연다. 요청을 검사하고 알맞은 모듈에 넘긴다.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace Sched
{
    // 고객에게 보여 줄 안내와 함께 일을 멈춘다
    public class Stop : Exception { public int Status; public Stop(int status, string text) : base(text) { Status = status; } }

    public class Req
    {
        public HttpListenerContext C;
        public string Method, Path, Ip, User = "", Staff = "";
        public string[] P;                                    // 주소를 / 로 나눈 것. 예: events, 번호
        public Dictionary<string, object> Body = new Dictionary<string, object>();
        public string At(int i) { return i < P.Length ? P[i] : ""; }
        public string Str(string name, int max, string label, bool must)
        {
            object v; string s = Body.TryGetValue(name, out v) ? v as string : null;
            s = (s ?? "").Trim();
            if (must && s == "") throw new Stop(400, label + ": 내용을 적어 주세요.");
            if (s.Length > max) throw new Stop(400, label + ": " + max + "자까지 적을 수 있습니다.");
            return s;
        }
        // 비밀번호는 앞뒤 빈칸도 그대로 둔다
        public string Raw(string name) { object v; return Body.TryGetValue(name, out v) ? (v as string ?? "") : ""; }
        public bool Yes(string name) { object v; return Body.TryGetValue(name, out v) && v is bool && (bool)v; }
        public string Cookie(string name) { Cookie c = C.Request.Cookies[name]; return c == null ? "" : c.Value; }
        public void SetCookie(string name, string value, int seconds)
        {
            C.Response.AppendHeader("Set-Cookie", name + "=" + value + "; Path=/; HttpOnly; SameSite=Strict; Max-Age=" + seconds + (C.Request.IsSecureConnection ? "; Secure" : ""));
        }
    }

    public static class Server
    {
        public static Db Db;
        public static string Root, Data;
        static readonly List<HttpListener> doors = new List<HttpListener>();
        public static DateTime Started;

        public static string Now() { return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"); }
        public static long Unix() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds; }
        public static Dictionary<string, object> Obj(params object[] kv)
        {
            var d = new Dictionary<string, object>();
            for (int i = 0; i < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1];
            return d;
        }

        public static void Start(string root, string data, int port, int staffPort)
        {
            Root = root; Data = data; Started = DateTime.Now;
            Directory.CreateDirectory(data);
            Db = new Db(Path.Combine(data, "schedule.db"));
            Db.Setup();
            Open(port, false);
            Open(staffPort, true);
            Ops.StartDaily();
        }
        public static void Stop()
        {
            Ops.StopDaily();
            foreach (var d in doors) d.Close();
            doors.Clear();
            Thread.Sleep(200);
            if (Db != null) Db.Dispose();
            Db = null;
        }

        static void Open(int port, bool staff)
        {
            var door = new HttpListener();
            door.Prefixes.Add("http://localhost:" + port + "/");      // 이 컴퓨터에서만 열린다
            door.Start();
            doors.Add(door);
            var t = new Thread(() =>
            {
                while (true)
                {
                    HttpListenerContext c;
                    try { c = door.GetContext(); } catch { return; }
                    ThreadPool.QueueUserWorkItem(_ => Handle(c, staff));
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        static void Handle(HttpListenerContext c, bool staff)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var q = new Req { C = c, Method = c.Request.HttpMethod, Path = c.Request.Url.AbsolutePath, Ip = c.Request.RemoteEndPoint.Address.ToString() };
            int status = 200;
            try
            {
                var h = c.Response.Headers;
                h["Content-Security-Policy"] = "default-src 'self'; frame-ancestors 'none'; form-action 'self'; base-uri 'none'";
                h["X-Content-Type-Options"] = "nosniff"; h["X-Frame-Options"] = "DENY"; h["Referrer-Policy"] = "no-referrer";
                h["Cache-Control"] = "no-store";                     // 로그아웃한 뒤 뒤로 가기로 보이지 않게
                if (!q.Path.StartsWith("/api/")) { SendFile(q, staff); status = c.Response.StatusCode; }
                else
                {
                    q.P = q.Path.Substring(5).Split('/');
                    foreach (string p in q.P) if (!Regex.IsMatch(p, "^[A-Za-z0-9_-]{1,64}$")) throw new Stop(404, "찾을 수 없습니다.");
                    ReadBody(q);
                    object answer = staff ? Admin.Route(q) : Route(q);
                    Send(c, 200, answer ?? Obj("ok", true));
                }
            }
            catch (Stop e) { status = e.Status; TrySend(c, status, e.Message); }
            catch (HttpListenerException) { status = 0; }            // 고객이 도중에 창을 닫음
            catch (Exception e)
            {
                status = 500;
                Ops.Error(e);
                TrySend(c, 500, "서버에서 문제가 생겼습니다. 잠시 뒤 다시 해 주세요.");
            }
            finally
            {
                try { c.Response.Close(); } catch { }
                Ops.Line(status + " " + q.Method + " " + q.Path + " " + clock.ElapsedMilliseconds + "ms " + (q.User + q.Staff));
            }
        }

        static void ReadBody(Req q)
        {
            if (q.Method == "GET") return;
            // 다른 사이트가 고객 몰래 보내는 요청을 막는다
            string origin = q.C.Request.Headers["Origin"];
            if (q.C.Request.Headers["X-Schedule"] != "1" || (origin != null && origin != q.C.Request.Url.GetLeftPart(UriPartial.Authority))) throw new Stop(403, "이 앱에서 보낸 요청이 아닙니다.");
            using (var m = new MemoryStream())
            {
                var b = new byte[8192]; int n;
                while ((n = q.C.Request.InputStream.Read(b, 0, b.Length)) > 0)
                {
                    m.Write(b, 0, n);
                    if (m.Length > 65536) throw new Stop(413, "보낸 내용이 너무 깁니다.");
                }
                if (m.Length == 0) return;
                try { q.Body = new JavaScriptSerializer().DeserializeObject(Encoding.UTF8.GetString(m.ToArray())) as Dictionary<string, object>; }
                catch (ArgumentException) { q.Body = null; }
                catch (InvalidOperationException) { q.Body = null; }
                if (q.Body == null) throw new Stop(400, "보낸 내용을 읽지 못했습니다.");
            }
        }

        static void Send(HttpListenerContext c, int status, object data)
        {
            var bytes = Encoding.UTF8.GetBytes(new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(data));
            c.Response.StatusCode = status;
            c.Response.ContentType = "application/json; charset=utf-8";
            c.Response.ContentLength64 = bytes.Length;
            c.Response.OutputStream.Write(bytes, 0, bytes.Length);
        }
        static void TrySend(HttpListenerContext c, int status, string text) { try { Send(c, status, Obj("error", text)); } catch { } }

        static void SendFile(Req q, bool staff)
        {
            string name = q.Path == "/" ? (staff ? "N07_admin.html" : "index.html") : q.Path.Substring(1);
            bool mine = name.StartsWith("N07_");
            var m = Regex.Match(name, @"^[A-Za-z0-9_]+\.(html|js|css)$");
            string file = Path.Combine(Root, "화면", m.Success ? name : "index.html");
            bool allowed = staff ? mine || name == "S08_style.css" || name == "S01_base.js" : !mine;      // 직원 화면은 직원용 문에서만
            if (q.Method != "GET" || !m.Success || !allowed || !File.Exists(file)) throw new Stop(404, "찾을 수 없습니다.");
            var bytes = File.ReadAllBytes(file);
            string ext = m.Groups[1].Value;
            q.C.Response.ContentType = (ext == "js" ? "text/javascript" : "text/" + ext) + "; charset=utf-8";
            q.C.Response.ContentLength64 = bytes.Length;
            q.C.Response.OutputStream.Write(bytes, 0, bytes.Length);
        }

        // 고객용 주소를 모듈에 나누어 준다. 로그인 없이 되는 것은 가입과 로그인뿐이다
        static object Route(Req q)
        {
            string key = q.Method + " " + q.At(0) + (q.P.Length > 1 ? "/*" : "") + (q.P.Length > 2 ? "/" + q.At(2) : "") + (q.P.Length > 3 ? "/*" : "");
            if (key == "POST signup") return Auth.SignUp(q);
            if (key == "POST login") return Auth.Login(q);
            Auth.Need(q);
            switch (key)
            {
                case "POST logout": return Auth.Logout(q);
                case "GET me": return Auth.Me(q);
                case "POST password": return Auth.ChangePassword(q);
                case "POST leave": return Auth.Leave(q);
                case "GET export": return Events.Export(q);
                case "GET events": return Events.List(q);
                case "POST events": return Events.Create(q);
                case "PATCH events/*": return Events.Update(q);
                case "DELETE events/*": return Events.Remove(q);
                case "PUT events/*/done": return Events.Done(q);
                case "POST orgs": return Orgs.Create(q);
                case "GET orgs/*": return Orgs.Get(q);
                case "DELETE orgs/*": return Orgs.Remove(q);
                case "POST orgs/*/invites": return Orgs.Invite(q);
                case "POST join": return Orgs.Join(q);
                case "PATCH orgs/*/members/*": return Orgs.SetRole(q);
                case "DELETE orgs/*/members/*": return Orgs.RemoveMember(q);
                case "POST orgs/*/calendars": return Orgs.AddCalendar(q);
                case "DELETE orgs/*/calendars/*": return Orgs.RemoveCalendar(q);
                case "PUT orgs/*/writers/*": return Orgs.SetWriter(q);
                case "GET inquiries": return Admin.MyInquiries(q);
                case "POST inquiries": return Admin.Ask(q);
            }
            throw new Stop(404, "찾을 수 없습니다.");
        }
    }
}
