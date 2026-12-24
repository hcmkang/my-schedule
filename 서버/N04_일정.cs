// N04 공동 일정 (개인 일정도 같은 길로 다룬다)
// 달력마다 권한을 확인하고, 화면의 입력 창(S05)과 똑같은 검사를 서버에서도 한다.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Sched
{
    public static class Events
    {
        static Db D { get { return Server.Db; } }
        static readonly string[] KINDS = { "lesson", "event", "task", "personal" };
        static readonly string[] TEXT = { "kind", "title", "start", "end", "from", "to", "repeat", "until", "place", "memo" };

        static bool IsDay(string s) { DateTime d; return DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && d.Year >= 1900 && d.Year <= 2100; }
        static bool IsTime(string s) { return Regex.IsMatch(s, @"^([01]\d|2[0-3]):[0-5]\d\z"); }
        static bool Before(string a, string b) { return string.CompareOrdinal(a, b) < 0; }

        // 보낸 내용을 e에 덮어쓰고, 잘못된 곳이 있으면 멈춘다
        static void Check(Row e, Dictionary<string, object> b)
        {
            object v;
            foreach (string k in TEXT) if (b.TryGetValue(k, out v)) { if (!(v is string)) throw new Stop(400, "보낸 내용의 모양이 맞지 않습니다."); e[k] = k == "memo" ? v : ((string)v).Trim(); }
            foreach (string k in new[] { "days", "skips" }) if (b.TryGetValue(k, out v))
            {
                if (!(v is IEnumerable) || v is string || v is IDictionary) throw new Stop(400, "보낸 내용의 모양이 맞지 않습니다.");
                var list = ((IEnumerable)v).Cast<object>().Select(x => x == null ? "" : x.ToString()).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
                if (list.Count > 400 || !list.All(x => k == "days" ? Regex.IsMatch(x, @"^[0-6]\z") : IsDay(x))) throw new Stop(400, "보낸 내용의 모양이 맞지 않습니다.");
                e[k] = string.Join(",", list);
            }
            Func<string, string> s = k => e.S(k);
            if (!KINDS.Contains(s("kind"))) throw new Stop(400, "종류를 골라 주세요.");
            if (s("title").Trim() == "") throw new Stop(400, "제목을 적어 주세요.");
            if (s("title").Length > 100 || s("place").Length > 100 || s("memo").Length > 2000) throw new Stop(400, "글이 너무 깁니다.");
            foreach (string k in new[] { "start", "end", "until" }) if (s(k) != "" && !IsDay(s(k))) throw new Stop(400, "날짜를 확인해 주세요.");
            foreach (string k in new[] { "from", "to" }) if (s(k) != "" && !IsTime(s(k))) throw new Stop(400, "시간을 확인해 주세요.");
            if (s("kind") == "task")
            {
                if (s("start") == "" && s("from") != "") throw new Stop(400, "마감 시간을 쓰려면 날짜도 정해 주세요.");
                e["end"] = s("start"); e["to"] = ""; e["repeat"] = "none"; e["until"] = ""; e["days"] = "";
                return;
            }
            if (s("start") == "") throw new Stop(400, "날짜를 정해 주세요.");
            if (s("repeat") == "") e["repeat"] = "none";
            if (s("repeat") != "none" && s("repeat") != "weekly" && s("repeat") != "yearly") throw new Stop(400, "되풀이를 골라 주세요.");
            if (s("repeat") != "none" || s("end") == "") e["end"] = s("start");
            if (Before(s("end"), s("start"))) throw new Stop(400, "끝나는 날은 시작 날짜와 같거나 뒤여야 합니다.");
            if (s("to") != "" && s("from") == "") throw new Stop(400, "시작 시간을 적어 주세요.");
            if (s("to") != "" && s("end") == s("start") && !Before(s("from"), s("to"))) throw new Stop(400, "끝 시간은 시작 시간보다 뒤여야 합니다.");
            if (s("repeat") == "weekly")
            {
                if (s("days") == "") throw new Stop(400, "요일을 하나 이상 골라 주세요.");
                if (s("until") != "" && Before(s("until"), s("start"))) throw new Stop(400, "마지막 날은 첫날과 같거나 뒤여야 합니다.");
            }
            else { e["days"] = ""; e["until"] = ""; }
        }

        static void NeedWrite(string user, string calendar)
        {
            int p = Orgs.Perm(user, calendar);
            if (p == 0) throw new Stop(404, "찾을 수 없습니다. 다른 사람이 이미 지운 일정일 수 있습니다.");
            if (p == 1) throw new Stop(403, "이 달력은 볼 수만 있습니다.");
        }
        static Row Find(Req q, bool write)
        {
            Row e = D.One("SELECT * FROM events WHERE id=?", q.At(1));
            if (e == null || Orgs.Perm(q.User, e.S("calendar_id")) == 0) throw new Stop(404, "찾을 수 없습니다. 다른 사람이 이미 지운 일정일 수 있습니다.");
            if (write) NeedWrite(q.User, e.S("calendar_id"));
            return e;
        }
        // 그사이 남이 고쳤으면 덮어쓰지 않는다
        static void SameRev(Req q, Row e)
        {
            object v; long rev = q.Body.TryGetValue("rev", out v) && v is int ? (int)v : -1;
            if (rev != e.N("rev")) throw new Stop(409, "그사이 " + Name(e.S("by")) + "님이 이 일정을 고쳤습니다. 창을 닫고 다시 열어 바뀐 내용을 확인해 주세요.");
        }
        static string Name(string id) { Row u = D.One("SELECT name FROM users WHERE id=?", id); return u == null ? "다른 회원" : u.S("name"); }
        static void Touch(string calendar) { D.X("UPDATE calendars SET rev=rev+1 WHERE id=?", calendar); }

        public static object Create(Req q)
        {
            string id = q.Str("id", 40, "번호", true), cal = q.Str("calendarId", 64, "달력", true);
            if (!Regex.IsMatch(id, @"^e[0-9a-f]{24}\z")) throw new Stop(400, "일정 번호의 모양이 맞지 않습니다.");
            return D.Tx(() =>
            {
                NeedWrite(q.User, cal);
                Row old = D.One("SELECT made_by, calendar_id FROM events WHERE id=?", id);
                if (old != null)
                {   // 답을 못 받아 다시 보낸 경우다. 두 건이 되지 않게 한다
                    if (old.S("made_by") == q.User && old.S("calendar_id") == cal) return (object)null;
                    throw new Stop(409, "이미 쓰고 있는 번호입니다.");
                }
                if (D.One("SELECT count(*) AS n FROM events WHERE calendar_id=?", cal).N("n") >= 5000) throw new Stop(409, "한 달력에는 일정을 5,000개까지 넣을 수 있습니다.");
                var e = new Row(); Check(e, q.Body);
                D.X("INSERT INTO events VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,1,?,?,?)", id, cal, e.S("kind"), e.S("title"), e.S("start"), e.S("end"), e.S("from"), e.S("to"), e.S("repeat"), e.S("until"), e.S("place"), e.S("memo"), e.S("days"), e.S("skips"), q.User, q.User, Server.Now());
                Touch(cal);
                Ops.Audit("일정", q.User, "넣기", id, q.Ip);
                return (object)null;
            });
        }
        public static object Update(Req q)
        {
            return D.Tx(() =>
            {
                Row e = Find(q, true); SameRev(q, e);
                string cal = e.S("calendar_id"), to = q.Body.ContainsKey("calendarId") ? q.Str("calendarId", 64, "달력", true) : cal;
                if (to != cal) NeedWrite(q.User, to);
                Check(e, q.Body);
                D.X("UPDATE events SET calendar_id=?,kind=?,title=?,start=?,\"end\"=?,\"from\"=?,\"to\"=?,repeat=?,until=?,place=?,memo=?,days=?,skips=?,rev=rev+1,by=?,at=? WHERE id=?", to, e.S("kind"), e.S("title"), e.S("start"), e.S("end"), e.S("from"), e.S("to"), e.S("repeat"), e.S("until"), e.S("place"), e.S("memo"), e.S("days"), e.S("skips"), q.User, Server.Now(), q.At(1));
                Touch(cal);
                if (to != cal)
                {   // 개인 달력으로 옮기면 남의 끝냄 표시를 지운다
                    Touch(to);
                    foreach (Row d in D.Q("SELECT user_id FROM done WHERE event_id=?", q.At(1))) if (Orgs.Perm(d.S("user_id"), to) == 0) D.X("DELETE FROM done WHERE event_id=? AND user_id=?", q.At(1), d.S("user_id"));
                }
                Ops.Audit("일정", q.User, "고치기", q.At(1), q.Ip);
                return (object)null;
            });
        }
        public static object Remove(Req q)
        {
            return D.Tx(() =>
            {
                Row e = Find(q, true); SameRev(q, e);
                D.X("DELETE FROM done WHERE event_id=?", q.At(1));
                D.X("DELETE FROM events WHERE id=?", q.At(1));
                Touch(e.S("calendar_id"));
                Ops.Audit("일정", q.User, "지우기", q.At(1), q.Ip);
                return (object)null;
            });
        }
        // 할 일의 끝냄은 사람마다 따로 표시한다. 보기만 하는 구성원도 자기 것은 표시할 수 있다
        public static object Done(Req q)
        {
            return D.Tx(() =>
            {
                Find(q, false);
                if (q.Yes("done")) D.X("INSERT OR IGNORE INTO done VALUES(?,?)", q.At(1), q.User);
                else D.X("DELETE FROM done WHERE event_id=? AND user_id=?", q.At(1), q.User);
                D.X("UPDATE users SET donerev=donerev+1 WHERE id=?", q.User);
                return (object)null;
            });
        }

        // 볼 수 있는 달력과 일정. 바뀐 것이 없으면 "같음"이라고만 답한다
        public static object List(Req q)
        {
            return D.Tx(() =>
            {
                var cals = D.Q("SELECT c.id, c.name, c.rev, c.org_id, o.name AS org FROM calendars c LEFT JOIN orgs o ON o.id=c.org_id WHERE c.user_id=? OR c.org_id IN (SELECT org_id FROM members WHERE user_id=?) ORDER BY c.org_id IS NOT NULL, o.name, c.name", q.User, q.User);
                string stamp = D.One("SELECT donerev FROM users WHERE id=?", q.User).S("donerev");
                foreach (Row c in cals) { c["write"] = Orgs.Perm(q.User, c.S("id")) == 2; c["shared"] = c.S("org_id") != ""; stamp += "|" + c.S("id") + c.S("rev") + c.S("write") + c.S("name") + c.S("org"); }
                stamp = Auth.Sha(stamp);
                if (q.C.Request.QueryString["stamp"] == stamp) return Server.Obj("same", true);
                var events = new List<object>();
                foreach (Row c in cals) foreach (Row e in D.Q("SELECT e.*, u.name AS who, d.user_id IS NOT NULL AS isdone FROM events e LEFT JOIN users u ON u.id=e.by LEFT JOIN done d ON d.event_id=e.id AND d.user_id=? WHERE e.calendar_id=?", q.User, c.S("id"))) events.Add(Out(e));
                return (object)Server.Obj("stamp", stamp, "calendars", cals, "events", events);
            });
        }
        static Dictionary<string, object> Out(Row e)
        {
            var o = Server.Obj("id", e.S("id"), "calendarId", e.S("calendar_id"), "rev", e.N("rev"), "by", e.S("who"), "at", e.S("at"), "done", e.N("isdone") == 1,
                "days", e.S("days").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray(), "skips", e.S("skips").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
            foreach (string k in TEXT) o[k] = e.S(k);
            return o;
        }
        // N09: 내 자료 내려받기
        public static object Export(Req q)
        {
            Ops.Audit("회원", q.User, "내 자료 내려받기", "", q.Ip);
            var events = D.Q("SELECT e.*, d.user_id IS NOT NULL AS isdone FROM events e JOIN calendars c ON c.id=e.calendar_id LEFT JOIN done d ON d.event_id=e.id AND d.user_id=? WHERE c.user_id=?", q.User, q.User).Select(Out).ToList();
            return Server.Obj("만든 때", Server.Now(), "회원", Auth.Me(q), "개인 일정", events);
        }
    }
}
