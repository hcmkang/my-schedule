// N01 회원과 로그인
// 가입, 로그인, 로그아웃, 비밀번호 바꾸기, 탈퇴. 다른 모듈에는 회원 번호(q.User)만 준다.
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Sched
{
    public static class Auth
    {
        const string COOKIE = "schedule";
        const int DAYS = 7, TRIES = 5, LOCK = 600;            // 7일 동안 로그인 유지, 5번 틀리면 10분 잠금
        static Db D { get { return Server.Db; } }

        // ───── 비밀번호와 임의 번호 ─────
        public static byte[] Random(int n) { var b = new byte[n]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); return b; }
        public static string Token(int n) { var s = new StringBuilder(); foreach (byte b in Random(n)) s.Append(b.ToString("x2")); return s.ToString(); }
        public static string Sha(string text) { using (var h = SHA256.Create()) { var s = new StringBuilder(); foreach (byte b in h.ComputeHash(Encoding.UTF8.GetBytes(text))) s.Append(b.ToString("x2")); return s.ToString(); } }
        // 되돌릴 수 없는 값으로 바꾼다. 일부러 21만 번 되풀이해 추측을 어렵게 한다
        public static string Hash(string password)
        {
            byte[] salt = Random(16);
            using (var k = new Rfc2898DeriveBytes(password, salt, 210000, HashAlgorithmName.SHA512)) return "pbkdf2-sha512$210000$" + Convert.ToBase64String(salt) + "$" + Convert.ToBase64String(k.GetBytes(32));
        }
        static readonly string Dummy = Hash("없는 회원일 때도 같은 시간이 걸리게 한다");
        public static bool Verify(string password, string saved)
        {
            string[] p = (string.IsNullOrEmpty(saved) ? Dummy : saved).Split('$');
            byte[] want = Convert.FromBase64String(p[3]), got;
            using (var k = new Rfc2898DeriveBytes(password, Convert.FromBase64String(p[2]), int.Parse(p[1]), HashAlgorithmName.SHA512)) got = k.GetBytes(32);
            int diff = 0; for (int i = 0; i < 32; i++) diff |= want[i] ^ got[i];
            return diff == 0 && !string.IsNullOrEmpty(saved);
        }
        public static string Email(Req q)
        {
            string e = q.Str("email", 200, "이메일", true).ToLowerInvariant();
            if (!Regex.IsMatch(e, @"^[^\s@<>]+@[^\s@<>]+\.[^\s@<>]+$")) throw new Stop(400, "이메일 주소를 확인해 주세요.");
            return e;
        }
        public static string NewPassword(Req q, string name)
        {
            string p = q.Raw(name);
            if (p.Length < 10 || p.Length > 200) throw new Stop(400, "비밀번호는 10자 이상으로 정해 주세요.");
            return p;
        }

        // ───── 가입과 로그인 ─────
        public static object SignUp(Req q)
        {
            string email = Email(q), name = q.Str("name", 30, "이름", true), pw = NewPassword(q, "password");
            if (!q.Yes("agree")) throw new Stop(400, "약관과 개인정보 안내에 동의해야 가입할 수 있습니다.");
            if (!q.Yes("over14")) throw new Stop(400, "지금은 만 14세 이상만 가입할 수 있습니다.");
            string hash = Hash(pw), id = "u" + Token(12);
            D.Tx(() =>
            {
                if (D.One("SELECT id FROM users WHERE email=?", email) != null) throw new Stop(409, "이미 가입한 이메일입니다.");
                D.X("INSERT INTO users(id,email,name,pw,created,agreed) VALUES(?,?,?,?,?,?)", id, email, name, hash, Server.Now(), "시험판 " + Server.Now());
                D.X("INSERT INTO calendars(id,user_id,name) VALUES(?,?,?)", "c" + Token(12), id, "내 일정");
                Ops.Audit("회원", id, "가입", "", q.Ip);
                return 0;
            });
            Begin(q, id);
            return null;
        }

        public static object Login(Req q)
        {
            string email = Email(q), pw = q.Raw("password");
            if (pw.Length > 200) throw new Stop(400, "비밀번호를 확인해 주세요.");
            Row u = D.One("SELECT * FROM users WHERE email=? AND deleted IS NULL", email);
            if (u != null && u.N("locked") > Server.Unix()) throw new Stop(429, "여러 번 틀려 잠시 막았습니다. 10분 뒤 다시 해 주세요.");
            bool ok = Verify(pw, u == null ? "" : u.S("pw"));
            if (!ok)
            {
                if (u != null) D.Tx(() =>
                {
                    D.X("UPDATE users SET fails=fails+1 WHERE id=?", u.S("id"));
                    if (D.One("SELECT fails FROM users WHERE id=?", u.S("id")).N("fails") >= TRIES) D.X("UPDATE users SET fails=0, locked=? WHERE id=?", Server.Unix() + LOCK, u.S("id"));
                    Ops.Audit("회원", u.S("id"), "로그인 실패", "", q.Ip);
                    return 0;
                });
                throw new Stop(401, "이메일이나 비밀번호가 맞지 않습니다.");
            }
            D.X("UPDATE users SET fails=0, locked=0 WHERE id=?", u.S("id"));
            Ops.Audit("회원", u.S("id"), "로그인", "", q.Ip);
            Begin(q, u.S("id"));
            return null;
        }
        // 로그인 표를 만든다. 데이터베이스에는 표의 지문만 남겨, 자료가 새도 로그인할 수 없게 한다
        static void Begin(Req q, string id)
        {
            string t = Token(32);
            D.X("DELETE FROM sessions WHERE expires<?", Server.Unix());
            D.X("INSERT INTO sessions VALUES(?,?,?)", Sha(t), id, Server.Unix() + DAYS * 86400);
            q.User = id;
            q.SetCookie(COOKIE, t, DAYS * 86400);
        }
        public static void Need(Req q)
        {
            string t = q.Cookie(COOKIE);
            Row s = t == "" ? null : D.One("SELECT user_id FROM sessions WHERE hash=? AND expires>?", Sha(t), Server.Unix());
            if (s == null) throw new Stop(401, "로그인해 주세요.");
            q.User = s.S("user_id");
        }
        public static object Logout(Req q)
        {
            D.X("DELETE FROM sessions WHERE hash=?", Sha(q.Cookie(COOKIE)));
            q.SetCookie(COOKIE, "", 0);
            Ops.Audit("회원", q.User, "로그아웃", "", q.Ip);
            return null;
        }

        // ───── 내 정보 ─────
        public static object Me(Req q)
        {
            Row u = D.One("SELECT id,email,name FROM users WHERE id=?", q.User);
            u["orgs"] = D.Q("SELECT o.id,o.name,o.suspended,m.role FROM members m JOIN orgs o ON o.id=m.org_id WHERE m.user_id=? ORDER BY o.name", q.User);
            return u;
        }
        static Row Confirm(Req q)
        {
            Row u = D.One("SELECT * FROM users WHERE id=?", q.User);
            if (u.N("locked") > Server.Unix()) throw new Stop(429, "여러 번 틀려 잠시 막았습니다. 10분 뒤 다시 해 주세요.");
            string pw = q.Raw("password");
            if (pw.Length > 200 || !Verify(pw, u.S("pw")))
            {
                D.X("UPDATE users SET fails=fails+1 WHERE id=?", q.User);
                D.X("UPDATE users SET fails=0, locked=? WHERE id=? AND fails>=?", Server.Unix() + LOCK, q.User, TRIES);
                throw new Stop(403, "지금 비밀번호가 맞지 않습니다.");
            }
            return u;
        }
        public static object ChangePassword(Req q)
        {
            string next = NewPassword(q, "next");
            Confirm(q);
            string hash = Hash(next);
            D.Tx(() =>
            {
                D.X("UPDATE users SET pw=?, fails=0 WHERE id=?", hash, q.User);
                D.X("DELETE FROM sessions WHERE user_id=? AND hash<>?", q.User, Sha(q.Cookie(COOKIE)));      // 다른 기기는 모두 로그아웃
                Ops.Audit("회원", q.User, "비밀번호 변경", "", q.Ip);
                return 0;
            });
            return null;
        }
        // 탈퇴: 개인 일정과 이메일을 바로 지운다. 공동 일정은 조직의 것이므로 남는다
        public static object Leave(Req q)
        {
            Confirm(q);
            D.Tx(() =>
            {
                foreach (Row o in D.Q("SELECT m.org_id, o.name FROM members m JOIN orgs o ON o.id=m.org_id WHERE m.user_id=? AND m.role='owner'", q.User))
                    if (D.One("SELECT 1 AS n FROM members WHERE org_id=? AND role='owner' AND user_id<>?", o.S("org_id"), q.User) == null)
                        throw new Stop(409, "'" + o.S("name") + "' 조직의 하나뿐인 소유자입니다. 다른 사람을 소유자로 정하거나 조직을 먼저 삭제해 주세요.");
                foreach (Row c in D.Q("SELECT id FROM calendars WHERE user_id=?", q.User)) Orgs.DropCalendar(c.S("id"));
                D.X("DELETE FROM members WHERE user_id=?", q.User);
                D.X("DELETE FROM writers WHERE user_id=?", q.User);
                D.X("DELETE FROM done WHERE user_id=?", q.User);
                D.X("DELETE FROM sessions WHERE user_id=?", q.User);
                D.X("DELETE FROM inquiries WHERE user_id=?", q.User);
                D.X("UPDATE users SET email=NULL, name='탈퇴한 회원', pw=NULL, deleted=? WHERE id=?", Server.Now(), q.User);
                Ops.Audit("회원", q.User, "탈퇴", "", q.Ip);
                return 0;
            });
            q.SetCookie(COOKIE, "", 0);
            return null;
        }
    }
}
