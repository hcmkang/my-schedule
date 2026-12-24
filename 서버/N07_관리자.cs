// N07 관리자 화면 (우리 직원용)
// 고객의 일정 제목과 메모를 꺼내는 길을 아예 만들지 않는다. 직원의 조회와 변경은 모두 기록한다.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace Sched
{
    public static class Admin
    {
        const string COOKIE = "staff", ABC = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        static Db D { get { return Server.Db; } }
        static string setupCode, setupKey;

        // 직원이 한 명도 없을 때만 쓰는 설치 번호. 서버 창에만 보인다
        public static string SetupCode()
        {
            if (D.One("SELECT 1 AS n FROM staff") != null) return "";
            return setupCode ?? (setupCode = Auth.Token(6));
        }

        // ───── 두 단계 인증: 휴대폰 인증 앱이 30초마다 만드는 여섯 자리 ─────
        static string NewKey() { return new string(Auth.Random(32).Select(b => ABC[b % 32]).ToArray()); }
        public static string Otp(string key, long step)
        {
            var bits = string.Concat(key.Select(c => Convert.ToString(ABC.IndexOf(c), 2).PadLeft(5, '0')));
            byte[] k = Enumerable.Range(0, bits.Length / 8).Select(i => Convert.ToByte(bits.Substring(i * 8, 8), 2)).ToArray(), n = BitConverter.GetBytes(step);
            Array.Reverse(n);
            using (var h = new HMACSHA1(k)) { byte[] x = h.ComputeHash(n); int o = x[19] & 15; return ((((x[o] & 127) << 24) | (x[o + 1] << 16) | (x[o + 2] << 8) | x[o + 3]) % 1000000).ToString("D6"); }
        }
        static long CheckOtp(string key, string code, long last)
        {
            long now = Server.Unix() / 30;
            for (long s = now - 1; s <= now + 1; s++) if (s > last && Otp(key, s) == code) return s;      // 한 번 쓴 번호는 다시 못 쓴다
            return 0;
        }

        public static object Route(Req q)
        {
            string key = q.Method + " " + q.At(0) + (q.P.Length > 1 ? "/*" : "");
            if (key == "GET hello") return Server.Obj("setup", SetupCode() != "");
            if (key == "POST key") { NeedSetup(q); setupKey = NewKey(); return Server.Obj("key", setupKey); }
            if (key == "POST setup") return Setup(q);
            if (key == "POST login") return Login(q);
            string t = q.Cookie(COOKIE);
            Row me = t == "" ? null : D.One("SELECT staff_id FROM staff_sessions WHERE hash=? AND expires>?", Auth.Sha(t), Server.Unix());
            if (me == null) throw new Stop(401, "로그인해 주세요.");
            q.Staff = me.S("staff_id");
            switch (key)
            {
                case "POST logout": D.X("DELETE FROM staff_sessions WHERE hash=?", Auth.Sha(t)); q.SetCookie(COOKIE, "", 0); Log(q, "로그아웃", ""); return null;
                case "GET status":
                    Log(q, "상태 보기", "");
                    var files = Ops.List();
                    return Server.Obj("started", Server.Started.ToString("yyyy-MM-dd HH:mm"), "users", D.One("SELECT count(*) AS n FROM users WHERE deleted IS NULL").N("n"),
                        "errors", D.One("SELECT count(*) AS n FROM audit WHERE kind='오류' AND at>?", DateTime.Now.AddDays(-1).ToString("yyyy-MM-dd HH:mm:ss")).N("n"),
                        "backup", files.Length == 0 ? "" : File.GetLastWriteTime(files[0]).ToString("yyyy-MM-dd HH:mm"), "backups", files.Length);
                case "POST backup": string f = Ops.Backup(); Log(q, "백업", ""); return Server.Obj("now", Ops.Counts(D), "restored", Ops.Test(f));
                case "GET orgs":
                    Log(q, "조직 목록 보기", "");
                    return D.Q("SELECT o.id,o.name,o.plan,o.suspended,o.created,(SELECT count(*) FROM members m WHERE m.org_id=o.id) AS members,(SELECT count(*) FROM events e JOIN calendars c ON c.id=e.calendar_id WHERE c.org_id=o.id) AS events FROM orgs o ORDER BY o.created DESC LIMIT 500");
                case "PATCH orgs/*":
                    if (D.X("UPDATE orgs SET suspended=? WHERE id=?", q.Yes("suspended") ? 1 : 0, q.At(1)) == 0) throw new Stop(404, "찾을 수 없습니다.");
                    Log(q, q.Yes("suspended") ? "이용 정지" : "정지 해제", q.At(1)); return null;
                case "GET inquiries":
                    Log(q, "문의 보기", "");
                    return D.Q("SELECT i.id,i.body,i.at,i.reply,i.replied,u.name,u.email FROM inquiries i JOIN users u ON u.id=i.user_id ORDER BY i.replied IS NOT NULL, i.id DESC LIMIT 300");
                case "PATCH inquiries/*":
                    if (D.X("UPDATE inquiries SET reply=?, replied=? WHERE id=?", q.Str("reply", 2000, "답변", true), Server.Now(), q.At(1)) == 0) throw new Stop(404, "찾을 수 없습니다.");
                    Log(q, "문의 답변", q.At(1)); return null;
                case "GET audit":
                    Log(q, "기록 보기", "");
                    return D.Q("SELECT at,kind,who,what,target,ip FROM audit ORDER BY id DESC LIMIT 300");
            }
            throw new Stop(404, "찾을 수 없습니다.");
        }
        static void Log(Req q, string what, string target) { Ops.Audit("직원", q.Staff, what, target, q.Ip); }

        static void NeedSetup(Req q) { if (SetupCode() == "" || q.Str("code", 40, "설치 번호", true) != setupCode) throw new Stop(403, "설치 번호가 맞지 않습니다. 서버 창에 보이는 번호를 적어 주세요."); }
        static object Setup(Req q)
        {
            NeedSetup(q);
            string email = Auth.Email(q), pw = Auth.NewPassword(q, "password");
            long step = setupKey == null ? 0 : CheckOtp(setupKey, q.Str("otp", 6, "인증 번호", true), 0);
            if (step == 0) throw new Stop(403, "인증 앱의 여섯 자리 번호가 맞지 않습니다.");
            string id = "s" + Auth.Token(12);
            D.X("INSERT INTO staff(id,email,pw,otp,laststep) VALUES(?,?,?,?,?)", id, email, Auth.Hash(pw), setupKey, step);
            setupCode = setupKey = null;
            q.Staff = id; Log(q, "직원 만들기", id); Begin(q);
            return null;
        }
        static object Login(Req q)
        {
            string email = Auth.Email(q), pw = q.Raw("password"), otp = q.Str("otp", 6, "인증 번호", true);
            Row s = D.One("SELECT * FROM staff WHERE email=?", email);
            if (s != null && s.N("locked") > Server.Unix()) throw new Stop(429, "여러 번 틀려 잠시 막았습니다. 10분 뒤 다시 해 주세요.");
            bool ok = pw.Length <= 200 && Auth.Verify(pw, s == null ? "" : s.S("pw"));
            long step = ok ? CheckOtp(s.S("otp"), otp, s.N("laststep")) : 0;
            if (step == 0 || D.X("UPDATE staff SET fails=0, laststep=? WHERE id=? AND laststep<?", step, s.S("id"), step) == 0)
            {
                if (s != null)
                {
                    D.X("UPDATE staff SET fails=fails+1 WHERE id=?", s.S("id"));
                    D.X("UPDATE staff SET fails=0, locked=? WHERE id=? AND fails>=5", Server.Unix() + 600, s.S("id"));
                    Ops.Audit("직원", s.S("id"), "로그인 실패", "", q.Ip);
                }
                throw new Stop(401, "이메일, 비밀번호, 인증 번호 가운데 맞지 않는 것이 있습니다.");
            }
            q.Staff = s.S("id"); Log(q, "로그인", ""); Begin(q);
            return null;
        }
        static void Begin(Req q)
        {
            string t = Auth.Token(32);
            D.X("DELETE FROM staff_sessions WHERE expires<?", Server.Unix());
            D.X("INSERT INTO staff_sessions VALUES(?,?,?)", Auth.Sha(t), q.Staff, Server.Unix() + 7200);       // 직원은 두 시간 뒤 저절로 로그아웃
            q.SetCookie(COOKIE, t, 7200);
        }

        // ───── 고객의 문의 ─────
        public static object Ask(Req q)
        {
            if (D.One("SELECT count(*) AS n FROM inquiries WHERE user_id=? AND replied IS NULL", q.User).N("n") >= 10) throw new Stop(429, "답변을 기다리는 문의가 10건 있습니다.");
            D.X("INSERT INTO inquiries(user_id,body,at) VALUES(?,?,?)", q.User, q.Str("body", 2000, "문의", true), Server.Now());
            return null;
        }
        public static object MyInquiries(Req q) { return D.Q("SELECT id,body,at,reply,replied FROM inquiries WHERE user_id=? ORDER BY id DESC LIMIT 50", q.User); }
    }
}
