// N02 조직과 권한
// 권한은 모두 여기서 확인한다. 화면에서 버튼을 숨기는 것은 막은 것이 아니다.
// owner 소유자, admin 관리자, member 구성원
using System;
using System.Collections.Generic;

namespace Sched
{
    public static class Orgs
    {
        static Db D { get { return Server.Db; } }

        // 이 회원이 이 달력을 0 볼 수 없음, 1 보기만, 2 고칠 수 있음
        public static int Perm(string user, string calendar)
        {
            Row c = D.One("SELECT * FROM calendars WHERE id=?", calendar);
            if (c == null) return 0;
            if (c.S("org_id") == "") return c.S("user_id") == user ? 2 : 0;
            string role = Role(user, c.S("org_id"));
            if (role == "") return 0;
            if (D.One("SELECT suspended FROM orgs WHERE id=?", c.S("org_id")).N("suspended") == 1) return 1;     // 이용 정지면 보기만
            if (role != "member") return 2;
            return D.One("SELECT 1 AS n FROM writers WHERE calendar_id=? AND user_id=?", calendar, user) != null ? 2 : 1;
        }
        public static string Role(string user, string org)
        {
            Row m = D.One("SELECT role FROM members WHERE org_id=? AND user_id=?", org, user);
            return m == null ? "" : m.S("role");
        }
        // 구성원이 아니면 조직이 있는지조차 알려 주지 않는다
        static string Need(Req q, bool manage)
        {
            string role = Role(q.User, q.At(1));
            if (role == "") throw new Stop(404, "찾을 수 없습니다.");
            if (manage && role == "member") throw new Stop(403, "관리자만 할 수 있습니다.");
            if (q.Method != "GET" && q.Method != "DELETE" && D.One("SELECT suspended FROM orgs WHERE id=?", q.At(1)).N("suspended") == 1) throw new Stop(403, "이용이 정지된 조직입니다.");
            return role;
        }

        public static object Create(Req q)
        {
            string name = q.Str("name", 60, "조직 이름", true), id = "o" + Auth.Token(12);
            return D.Tx(() =>
            {
                if (D.One("SELECT count(*) AS n FROM members WHERE user_id=? AND role='owner'", q.User).N("n") >= 10) throw new Stop(409, "조직은 10개까지 만들 수 있습니다.");
                D.X("INSERT INTO orgs(id,name,plan,created) VALUES(?,?,?,?)", id, name, "시험판", Server.Now());
                D.X("INSERT INTO members VALUES(?,?,?,?)", id, q.User, "owner", Server.Now());
                D.X("INSERT INTO calendars(id,org_id,name) VALUES(?,?,?)", "c" + Auth.Token(12), id, "공동 일정");
                Ops.Audit("조직", q.User, "조직 만들기", id, q.Ip);
                return Server.Obj("id", id);
            });
        }
        public static object Get(Req q)
        {
            string role = Need(q, false), id = q.At(1);
            Row o = D.One("SELECT id,name,plan,suspended FROM orgs WHERE id=?", id);
            o["role"] = role;
            // 이메일은 관리하는 사람에게만 보인다
            o["members"] = D.Q("SELECT u.id,u.name," + (role == "member" ? "''" : "u.email") + " AS email,m.role FROM members m JOIN users u ON u.id=m.user_id WHERE m.org_id=? ORDER BY u.name", id);
            var cals = D.Q("SELECT id,name FROM calendars WHERE org_id=? ORDER BY name", id);
            foreach (Row c in cals) { var w = new List<string>(); foreach (Row x in D.Q("SELECT user_id FROM writers WHERE calendar_id=?", c.S("id"))) w.Add(x.S("user_id")); c["writers"] = w; }
            o["calendars"] = cals;
            return o;
        }
        public static object Remove(Req q)
        {
            return D.Tx(() =>
            {
                if (Need(q, true) != "owner") throw new Stop(403, "소유자만 조직을 삭제할 수 있습니다.");
                string id = q.At(1);
                if (q.Str("name", 60, "조직 이름", true) != D.One("SELECT name FROM orgs WHERE id=?", id).S("name")) throw new Stop(400, "조직 이름이 맞지 않습니다.");
                foreach (Row c in D.Q("SELECT id FROM calendars WHERE org_id=?", id)) DropCalendar(c.S("id"));
                D.X("DELETE FROM invites WHERE org_id=?", id);
                D.X("DELETE FROM members WHERE org_id=?", id);
                D.X("DELETE FROM orgs WHERE id=?", id);
                Ops.Audit("조직", q.User, "조직 삭제", id, q.Ip);
                return (object)null;
            });
        }

        // ───── 구성원 ─────
        public static object Invite(Req q)
        {
            string role = q.Str("role", 10, "권한", true), code = Auth.Token(16);
            if (role != "member" && role != "admin") throw new Stop(400, "권한을 골라 주세요.");
            if (Need(q, true) != "owner" && role == "admin") throw new Stop(403, "관리자는 소유자만 초대할 수 있습니다.");
            D.X("DELETE FROM invites WHERE expires<?", Server.Unix());
            D.X("INSERT INTO invites VALUES(?,?,?,?)", Auth.Sha(code), q.At(1), role, Server.Unix() + 7 * 86400);
            Ops.Audit("조직", q.User, "초대 만들기", q.At(1), q.Ip);
            return Server.Obj("code", code);
        }
        public static object Join(Req q)
        {
            string hash = Auth.Sha(q.Str("code", 64, "초대 번호", true));
            return D.Tx(() =>
            {
                Row v = D.One("SELECT i.*, o.name, o.suspended FROM invites i JOIN orgs o ON o.id=i.org_id WHERE i.hash=? AND i.expires>?", hash, Server.Unix());
                if (v == null) throw new Stop(404, "쓸 수 없는 초대입니다. 이미 썼거나 7일이 지났습니다.");
                if (v.N("suspended") == 1) throw new Stop(403, "이용이 정지된 조직입니다.");
                if (Role(q.User, v.S("org_id")) != "") throw new Stop(409, "이미 들어 있는 조직입니다.");
                if (!q.Yes("yes")) return Server.Obj("name", v.S("name"), "role", v.S("role"));                  // 먼저 이름을 보여 주고 묻는다
                D.X("DELETE FROM invites WHERE hash=?", hash);
                D.X("INSERT INTO members VALUES(?,?,?,?)", v.S("org_id"), q.User, v.S("role"), Server.Now());
                Ops.Audit("조직", q.User, "조직 들어가기", v.S("org_id"), q.Ip);
                return Server.Obj("id", v.S("org_id"));
            });
        }
        static void KeepOwner(string org, string user)
        {
            if (D.One("SELECT 1 AS n FROM members WHERE org_id=? AND role='owner' AND user_id<>?", org, user) == null) throw new Stop(409, "소유자가 한 명은 있어야 합니다. 다른 사람을 먼저 소유자로 정해 주세요.");
        }
        public static object SetRole(Req q)
        {
            string org = q.At(1), who = q.At(3), role = q.Str("role", 10, "권한", true);
            return D.Tx(() =>
            {
                if (Need(q, true) != "owner") throw new Stop(403, "소유자만 권한을 바꿀 수 있습니다.");
                if (role != "owner" && role != "admin" && role != "member") throw new Stop(400, "권한을 골라 주세요.");
                string old = Role(who, org);
                if (old == "") throw new Stop(404, "찾을 수 없습니다.");
                if (old == "owner" && role != "owner") KeepOwner(org, who);
                D.X("UPDATE members SET role=? WHERE org_id=? AND user_id=?", role, org, who);
                Ops.Audit("조직", q.User, "권한 변경 " + role, org + " " + who, q.Ip);
                return (object)null;
            });
        }
        public static object RemoveMember(Req q)
        {
            string org = q.At(1), who = q.At(3);
            return D.Tx(() =>
            {
                string mine = Need(q, false), role = Role(who, org);
                if (role == "") throw new Stop(404, "찾을 수 없습니다.");
                if (who != q.User && !(mine == "owner" || (mine == "admin" && role == "member"))) throw new Stop(403, "이 구성원을 내보낼 권한이 없습니다.");
                if (role == "owner") KeepOwner(org, who);
                D.X("DELETE FROM done WHERE user_id=? AND event_id IN (SELECT e.id FROM events e JOIN calendars c ON c.id=e.calendar_id WHERE c.org_id=?)", who, org);
                D.X("DELETE FROM writers WHERE user_id=? AND calendar_id IN (SELECT id FROM calendars WHERE org_id=?)", who, org);
                D.X("DELETE FROM members WHERE org_id=? AND user_id=?", org, who);
                Ops.Audit("조직", q.User, "구성원 내보내기", org + " " + who, q.Ip);
                return (object)null;
            });
        }

        // ───── 공동 달력 ─────
        public static object AddCalendar(Req q)
        {
            string name = q.Str("name", 40, "달력 이름", true);
            return D.Tx(() =>
            {
                Need(q, true);
                if (D.One("SELECT count(*) AS n FROM calendars WHERE org_id=?", q.At(1)).N("n") >= 20) throw new Stop(409, "달력은 20개까지 만들 수 있습니다.");
                D.X("INSERT INTO calendars(id,org_id,name) VALUES(?,?,?)", "c" + Auth.Token(12), q.At(1), name);
                Ops.Audit("조직", q.User, "달력 만들기", q.At(1), q.Ip);
                return (object)null;
            });
        }
        static void NeedCalendar(Req q) { if (D.One("SELECT 1 AS n FROM calendars WHERE id=? AND org_id=?", q.At(3), q.At(1)) == null) throw new Stop(404, "찾을 수 없습니다."); }
        public static object RemoveCalendar(Req q)
        {
            return D.Tx(() =>
            {
                Need(q, true); NeedCalendar(q);
                DropCalendar(q.At(3));
                Ops.Audit("조직", q.User, "달력 삭제", q.At(3), q.Ip);
                return (object)null;
            });
        }
        public static void DropCalendar(string id)
        {
            D.X("DELETE FROM done WHERE event_id IN (SELECT id FROM events WHERE calendar_id=?)", id);
            D.X("DELETE FROM events WHERE calendar_id=?", id);
            D.X("DELETE FROM writers WHERE calendar_id=?", id);
            D.X("DELETE FROM calendars WHERE id=?", id);
        }
        // 구성원 한 명이 이 달력을 고칠 수 있게 하거나 막는다
        public static object SetWriter(Req q)
        {
            string who = q.Str("user", 64, "구성원", true);
            return D.Tx(() =>
            {
                Need(q, true); NeedCalendar(q);
                if (Role(who, q.At(1)) == "") throw new Stop(404, "찾을 수 없습니다.");
                if (q.Yes("write")) D.X("INSERT OR IGNORE INTO writers VALUES(?,?)", q.At(3), who);
                else D.X("DELETE FROM writers WHERE calendar_id=? AND user_id=?", q.At(3), who);
                Ops.Audit("조직", q.User, q.Yes("write") ? "쓰기 허락" : "쓰기 막기", q.At(3) + " " + who, q.Ip);
                return (object)null;
            });
        }
    }
}
