// N08 기록·감시·백업
// 일정의 제목이나 메모, 비밀번호는 절대로 기록하지 않는다.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Sched
{
    public static class Ops
    {
        const int KEEP = 14;                                   // 백업은 최근 14개만 남긴다
        static readonly object fileGate = new object(), backupGate = new object();
        static Timer daily;
        static Db D { get { return Server.Db; } }

        // ───── 기록 ─────
        public static void Audit(string kind, string who, string what, string target, string ip)
        {
            D.X("INSERT INTO audit(at,kind,who,what,target,ip) VALUES(?,?,?,?,?,?)", Server.Now(), kind, who, what, target, ip);
        }
        public static void Line(string text)
        {
            try
            {
                string dir = Path.Combine(Server.Data, "기록"); Directory.CreateDirectory(dir);
                lock (fileGate) File.AppendAllText(Path.Combine(dir, "서버_" + DateTime.Now.ToString("yyyyMMdd") + ".log"), Server.Now() + " " + text + "\r\n", Encoding.UTF8);
            }
            catch (IOException) { }
        }
        public static void Error(Exception e)
        {
            Line("오류 " + e);
            Console.ForegroundColor = ConsoleColor.Red; Console.WriteLine(Server.Now() + " 오류가 났습니다. 자료 폴더의 기록을 확인하세요: " + e.GetType().Name); Console.ResetColor();
            try { Audit("오류", "서버", e.GetType().Name, "", ""); } catch { }
        }

        // ───── 백업 ─────
        static string Dir { get { string d = Path.Combine(Server.Data, "백업"); Directory.CreateDirectory(d); return d; } }
        static byte[] Key(string data)
        {
            string f = Path.Combine(data, "백업열쇠.txt");
            if (!File.Exists(f)) File.WriteAllText(f, Convert.ToBase64String(Auth.Random(64)));
            return Convert.FromBase64String(File.ReadAllText(f).Trim());
        }
        public static string[] List() { return Directory.GetFiles(Dir, "백업_*.bak").OrderByDescending(x => x).ToArray(); }

        // 자료를 한 파일로 떠서 암호화한다. 앞 32자리는 바뀌었는지 알아보는 표시다
        public static string Backup()
        {
            lock (backupGate)
            {
                string file = Path.Combine(Dir, "백업_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".bak"), temp = file + ".tmp";
                try
                {
                    D.Q("VACUUM INTO ?", temp);
                    byte[] key = Key(Server.Data), plain = File.ReadAllBytes(temp), iv = Auth.Random(16), body;
                    using (var aes = Aes.Create()) { aes.Key = key.Take(32).ToArray(); aes.IV = iv; using (var t = aes.CreateEncryptor()) body = iv.Concat(t.TransformFinalBlock(plain, 0, plain.Length)).ToArray(); }
                    using (var h = new HMACSHA256(key.Skip(32).ToArray())) File.WriteAllBytes(file, h.ComputeHash(body).Concat(body).ToArray());
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
                foreach (string old in List().Skip(KEEP)) File.Delete(old);
                return file;
            }
        }
        // 백업을 풀어 자료 파일로 만든다. 열쇠가 다르거나 파일이 상했으면 멈춘다
        public static void Restore(string file, string data, string target)
        {
            if (!File.Exists(Path.Combine(data, "백업열쇠.txt"))) throw new Exception("백업열쇠.txt가 없습니다.");
            byte[] key = Key(data), all = File.ReadAllBytes(file), body = all.Skip(32).ToArray();
            using (var h = new HMACSHA256(key.Skip(32).ToArray())) if (!h.ComputeHash(body).SequenceEqual(all.Take(32))) throw new Exception("백업 파일이 상했거나 열쇠가 다릅니다.");
            using (var aes = Aes.Create()) { aes.Key = key.Take(32).ToArray(); aes.IV = body.Take(16).ToArray(); using (var t = aes.CreateDecryptor()) File.WriteAllBytes(target, t.TransformFinalBlock(body, 16, body.Length - 16)); }
        }
        public static string Counts(Db db) { return string.Join(", ", new[] { "users", "orgs", "members", "calendars", "events", "audit" }.Select(t => t + " " + db.One("SELECT count(*) AS n FROM " + t).N("n"))); }
        // 방금 만든 백업을 실제로 되살려 건수를 센다
        public static string Test(string file)
        {
            string temp = Path.Combine(Dir, "되살리기시험_" + Auth.Token(6) + ".db");
            try { Restore(file, Server.Data, temp); using (var db = new Db(temp)) { if (db.One("PRAGMA integrity_check").Values.First().ToString() != "ok") throw new Exception("되살린 자료가 상했습니다."); return Counts(db); } }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        // 한 시간마다 살펴, 오늘 백업이 없으면 만든다
        public static void StartDaily()
        {
            daily = new Timer(_ =>
            {
                try { if (!List().Any(f => Path.GetFileName(f).StartsWith("백업_" + DateTime.Now.ToString("yyyyMMdd")))) { string f = Backup(); Test(f); Line("백업 " + Path.GetFileName(f)); } }
                catch (Exception e) { Error(e); }
            }, null, 3000, 3600000);
        }
        public static void StopDaily() { if (daily != null) { using (var done = new ManualResetEvent(false)) if (daily.Dispose(done)) done.WaitOne(10000); daily = null; } }
    }
}
