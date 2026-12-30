"""Tests for setup_ags.py with a fake AGS, so they need no account: python -m unittest discover Tools/ags_setup"""
import contextlib
import copy
import io
import json
import shutil
import ssl
import tempfile
import unittest
from datetime import datetime, timedelta
from pathlib import Path
from unittest import mock

import setup_ags
from setup_ags import API_ERROR, CliError, DATA, Setup, SetupError

NAMESPACE, URL = "mystudio-bytepop", "https://ags.test"
LISTS = {"iam clients": "clients", "platform currencies": "currencies", "social stat-definitions": "stats",
         "social stat-cycles": "cycles", "platform categories": "categories", "platform views": "views",
         "platform sections": "sections", "platform rewards": "rewards", "challenge challenges": "challenges",
         "challenge goals": "goals"}


def change(name, key="title", action="CREATE"):
    return {key: name, "action": action}


def days_later(time, days):
    return setup_ags.utc(datetime.fromisoformat(time.replace("Z", "+00:00")) + timedelta(days=days))


class FakeAgs:
    """Keeps created objects in memory and answers like the AGS CLI."""

    def __init__(self, *_):
        self.namespace, self.base_url = NAMESPACE, URL
        self.data = {name: [] for name in LISTS.values()}
        self.data["clients"] = [{"clientId": "c1", "clientName": "Default Game Client", "oauthClientType": "Public",
                                 "redirectUri": "http://127.0.0.1"}]
        self.device = None
        self.schedules = {}
        self.panels, self.records = {}, {}
        self.draft = self.published = None
        self.items, self.live_items, self.changes = [], [], []
        self.selected = []
        self.also_selects = None  # The name of a change that AGS selects together with any other one.
        self.writes = []
        self.broken = None  # A command that AGS refuses, also when it only reads.
        self.fail = None  # Called with (command, body); returns an exit code to refuse a write.
        self.parent = "mystudio"

    def sign_in(self):
        pass

    def rows(self, command, *options):
        result = self(command, *options)
        return result if isinstance(result, list) else result["data"]

    all_rows = setup_ags.Ags.all_rows

    def __call__(self, command, *options, body=None):
        if command == self.broken:
            raise CliError(command, API_ERROR, "Error code 20013 (You do not have permission for this operation)")
        group, method = command.rsplit(" ", 1)
        option = dict(zip(options[::2], options[1::2]))
        first = int(option.get("--offset", 0))
        page = slice(first, first + int(option.get("--limit", 20)))
        if method not in ("list", "get"):
            code = self.fail and self.fail(command, body)
            if code:
                raise CliError(command, code, "refused")
            if method not in ("generate-upload-url", "select", "unselect-all"):  # Changes nothing by itself.
                self.writes.append((command, body))
        if group == "platform stores":
            if method == "list":
                return [s for s in (self.published, self.draft) if s]
            self.draft = {"storeId": "draft", "title": body["title"], "published": False}
            self.changes.append(change(body["title"]))
            return self.draft
        if group == "platform items":
            if method == "list":
                return {"data": (self.items if option["--store-id"] == "draft" else self.live_items)[page]}
            if method == "create":
                self.items.append({**body, "itemId": f"id-{body['sku']}"})
                self.changes.append(change(body["sku"], "sku"))
                for item in self.items:  # Like AGS, which lists published items as updated when a bundle uses them.
                    if self.published and item["itemId"] in body.get("itemIds", []):
                        item.update(updatedAt="now", boundItemIds=[self.items[-1]["itemId"]])
                        self.changes.append(change(item["sku"], "sku", "UPDATE"))
                return self.items[-1]
            item = next(i for i in self.items if i["itemId"] == option["--item-id"])
            item.update(body or {})
            return item
        if group == "platform catalog-changes":
            for number, one in enumerate(self.changes):
                one.setdefault("changeId", f"{number}-{len(self.writes)}")
            if method == "list":
                return {"data": [c for c in self.changes if c in self.selected or "--selected" not in option][page]}
            if method == "unselect-all":
                self.selected = []
                return {}
            if method == "select":
                self.selected += [c for c in self.changes if c["changeId"] == option["--change-id"]
                                  or self.also_selects in c.values()]
                return {}
            assert method == "publish-selected"
            skus = {c.get("sku") for c in self.selected}
            self.live_items = [i for i in self.live_items if i["sku"] not in skus] + \
                copy.deepcopy([i for i in self.items if i["sku"] in skus])
            self.changes, self.selected = [c for c in self.changes if c not in self.selected], []
            self.published = {"storeId": "live", "title": "published", "published": True}
            return {}
        if group == "iam platform-credentials":
            if method == "get" and self.device is None:
                raise CliError(command, API_ERROR, "Record not found")
            self.device = {**(self.device or {}), **(body or {})}
            return self.device
        if command == "basic namespaces get":
            return {"namespace": NAMESPACE, "parentNamespace": self.parent}
        if command == "social stat-cycles bulk-add":
            for stat in self.data["stats"]:
                if stat["statCode"] in body["statCodes"]:
                    stat["cycleIds"] = [option["--cycle-id"]]
            return {}
        challenge = option.get("--challenge-code")
        if command == "challenge schedules list":
            return {"data": [s for s in self.schedules.get(challenge, []) if s["startTime"] <= option["--date-time"]]}
        if command == "challenge challenges randomize":
            goals = [g for g in self.data["goals"] if g["challengeCode"] == challenge]
            start = next(c["startDate"] for c in self.data["challenges"] if c["code"] == challenge)
            self.schedules[challenge] = [{"goals": goals[:1], "startTime": start, "endTime": days_later(start, 7)}]
            return []
        if group in ("cloud-save game-files", "cloud-save game-records"):
            saved, key = self.panels if group.endswith("files") else self.records, option.get("--key") or body["key"]
            if method == "get" and key not in saved:
                raise CliError(command, API_ERROR, "Record not found")
            if method == "generate-upload-url":
                return {"url": "https://upload.test/secret", "file_location": f"/{key}.png"}
            if command in ("cloud-save game-files create", "cloud-save game-records update-concurrent"):
                saved[key] = body
            if method == "update":
                saved[key]["binary_info"] = {"url": f"https://cdn.test{body['file_location']}"}
            return saved[key]
        rows = self.data[LISTS[group]]
        if method == "list":
            return {"data": [r for r in rows if group != "challenge goals" or r["challengeCode"] == challenge]}
        rows.append({**body, "id": f"id-{len(rows)}", "viewId": "view", "challengeCode": challenge})
        if group in ("platform views", "platform sections"):
            self.changes.append(change(body["name"]))
        if group == "platform categories":
            self.changes.append(change(body["categoryPath"], "categoryPath"))
        return rows[-1]


class SetupTests(unittest.TestCase):
    def setUp(self):
        self.ags = FakeAgs()
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.resources = Path(folder.name)
        self.deployment = self.resources / "BytePopDeployment.json"
        self.deployment.write_text(json.dumps({"namespaceId": "someone-else", "currency": "COIN",
                                               "appleProducts": ["a"], "googleProducts": ["a"],
                                               "privacyPolicyUrl": "https://someone.test"}), encoding="utf-8")
        icon = [{"imageUrl": "https://cdn.test/icon.png"}]
        for patch in (mock.patch.object(setup_ags, "Ags", lambda *_: self.ags),
                      mock.patch.object(setup_ags, "RESOURCES", self.resources),
                      mock.patch.object(setup_ags.time, "sleep"),
                      mock.patch.object(Setup, "upload_icon", lambda *_: icon),
                      mock.patch.object(Setup, "upload")):
            patch.start()
            self.addCleanup(patch.stop)

    def run_main(self, answer=NAMESPACE, *options):
        output = io.StringIO()
        with mock.patch("builtins.input", lambda _: answer), contextlib.redirect_stdout(output):
            setup_ags.main(["--namespace", NAMESPACE, "--base-url", URL, *options])
        return output.getvalue()

    def read(self, name):
        return json.loads((self.resources / name).read_text(encoding="utf-8"))

    def test_first_run_creates_everything(self):
        self.run_main()
        self.assertEqual({i["sku"] for i in self.ags.live_items}, {i["sku"] for i in DATA["items"]})
        self.assertEqual({s["name"] for s in self.ags.data["sections"]}, {s["name"] for s in DATA["sections"]})
        self.assertEqual(len(self.ags.data["stats"]), 5)
        self.assertEqual({s["statCode"] for s in self.ags.data["stats"] if s.get("cycleIds")},
                         set(DATA["cycle"]["statistics"]))
        self.assertTrue(self.ags.device["IsActive"])
        self.assertEqual(self.ags.data["rewards"][0]["rewardConditions"][0]["rewardItems"][0]["itemId"], "id-bytepop_coin")

    def test_first_run_creates_the_challenges_and_events(self):
        self.run_main()
        goals = {}
        for goal in self.ags.data["goals"]:
            goals.setdefault(goal["challengeCode"], []).append(goal["code"])
        events = [g["code"] for g in DATA["challenge"]["goals"]]
        self.assertEqual(goals, {"bytepop-weekly-star-sprint": events, **{code: [code] for code in events}})
        self.assertEqual({c["code"] for c in self.ags.data["challenges"]}, set(goals))
        self.assertEqual(set(self.ags.schedules), set(goals))
        self.assertEqual({key: panel["set_by"] for key, panel in self.ags.panels.items()}, dict.fromkeys(events, "SERVER"))
        self.assertTrue(all((setup_ags.HERE / "images/panels" / f"{code}.png").is_file() for code in events))
        record = self.ags.records["bytepop-featured-event"]
        self.assertEqual((record["value"], record["set_by"]), ({"event": "bytepop-weekly-star-sprint"}, "SERVER"))

    def test_picks_the_first_goal_even_if_ags_planned_the_next_week(self):
        self.run_main()
        code = DATA["challenge"]["code"]
        week = self.ags.schedules[code][0]
        later = {**week, "startTime": week["endTime"], "endTime": days_later(week["endTime"], 7)}
        self.ags.schedules[code] = [later]
        self.assertIn(f"pick the first goal of {code}", self.run_main())
        self.assertEqual(self.ags.schedules[code], [week])
        self.ags.schedules[code] = [later, week]
        self.assertIn("everything it needs", self.run_main())

    def test_keeps_the_event_you_chose(self):
        self.run_main()
        self.ags.records["bytepop-featured-event"] = {"value": {"event": "mine"}}
        self.run_main()
        self.assertEqual(self.ags.records["bytepop-featured-event"], {"value": {"event": "mine"}})

    def test_does_not_treat_other_errors_as_missing(self):
        self.run_main()
        self.ags.records["bytepop-featured-event"] = {"value": {"event": "mine"}}
        self.ags.writes.clear()
        for command in ("cloud-save game-records get", "cloud-save game-files get", "iam platform-credentials get"):
            with self.subTest(command):
                self.ags.broken = command
                with self.assertRaisesRegex(SetupError, "do not have permission"):
                    self.run_main()
        self.assertEqual(self.ags.writes, [])
        self.assertEqual(self.ags.records["bytepop-featured-event"], {"value": {"event": "mine"}})

    def test_shows_why_the_namespace_cannot_be_opened(self):
        self.ags.broken = "basic namespaces get"
        with self.assertRaisesRegex(SetupError, f"Could not open the namespace {NAMESPACE}(?s:.*)do not have permission"):
            self.run_main()

    def test_adds_an_image_that_was_not_uploaded(self):
        self.run_main()
        panel = self.ags.panels["bytepop-event-color-rush"]
        del panel["binary_info"]
        self.ags.writes.clear()
        self.run_main()
        self.assertIn("binary_info", panel)
        self.assertNotIn("cloud-save game-files create", [command for command, _ in self.ags.writes])

    def test_first_run_connects_the_game(self):
        self.run_main()
        self.assertEqual(self.read("AccelByteSDKConfig.json")["Default"]["Namespace"], NAMESPACE)
        self.assertEqual(self.read("AccelByteSDKOAuthConfig.json")["Default"], {"ClientId": "c1", "ClientSecret": ""})
        self.assertEqual(self.read("BytePopDeployment.json"), {"namespaceId": NAMESPACE, "currency": "COIN",
                                                               "appleProducts": [], "googleProducts": [],
                                                               "privacyPolicyUrl": ""})

    def test_second_run_changes_nothing(self):
        self.run_main()
        self.ags.writes.clear()
        before = {p.name: p.read_bytes() for p in self.resources.iterdir()}
        self.assertIn("everything it needs", self.run_main())
        self.assertEqual(self.ags.writes, [])
        self.assertEqual({p.name: p.read_bytes() for p in self.resources.iterdir()}, before)

    def test_preview_and_wrong_answer_change_nothing(self):
        self.assertIn("create item bytepop_hammer", self.run_main(NAMESPACE, "--preview"))
        with self.assertRaisesRegex(SetupError, "Nothing was changed"):
            self.run_main("yes")
        self.assertEqual(self.ags.writes, [])
        self.assertEqual([p.name for p in self.resources.iterdir()], ["BytePopDeployment.json"])

    def test_preview_lists_exactly_what_the_run_does(self):
        def silent(apply):
            with contextlib.redirect_stdout(io.StringIO()):
                return Setup(self.ags, apply).run().todo
        self.assertEqual(silent(False), silent(True))

    def test_a_failure_at_any_step_can_be_continued(self):
        self.run_main()
        expected = len(self.ags.writes)
        original = self.deployment.read_text(encoding="utf-8").replace(NAMESPACE, "someone-else")
        for step in range(expected):
            with self.subTest(step=step):
                self.ags = FakeAgs()
                self.deployment.write_text(original, encoding="utf-8")
                self.ags.fail = lambda command, body: 1 if len(self.ags.writes) == step else None
                with self.assertRaises(SetupError):
                    self.run_main()
                self.assertEqual(self.read("BytePopDeployment.json")["namespaceId"], "someone-else")
                self.ags.fail = None
                self.run_main()
                self.assertEqual(len(self.ags.writes), expected)
                self.assertEqual(len(self.ags.live_items), len(DATA["items"]))

    def test_challenge_waits_for_monday_if_it_cannot_start_now(self):
        tries = []

        def refuse_first(command, body):
            if command == "challenge challenges create":
                tries.append(body["startDate"])
                return 1 if len(tries) == 1 else None
        self.ags.fail = refuse_first
        self.assertIn("next Monday", self.run_main())
        self.assertEqual(len(tries), 5)
        self.assertTrue(tries[1].endswith("T00:00:00Z"))

    def test_stops_at_another_published_store(self):
        self.ags.published = {"storeId": "live", "title": "published", "published": True}
        with self.assertRaisesRegex(SetupError, "another published store"):
            self.run_main()
        self.assertEqual(self.ags.writes, [])

    def test_stops_at_items_published_from_another_store(self):
        self.run_main()
        self.ags.live_items.append({"sku": "sword"})
        with self.assertRaisesRegex(SetupError, "sword"):
            self.run_main()

    def add_sword(self):
        self.ags.items.append({"sku": "sword", "itemId": "id-sword"})
        self.ags.changes.append(change("sword", "sku"))

    def check_only_byte_pop_is_live(self):
        self.assertEqual({i["sku"] for i in self.ags.live_items}, {i["sku"] for i in DATA["items"]})
        self.assertEqual([c.get("sku") for c in self.ags.changes], ["sword"])

    def test_leaves_unpublished_changes_of_others(self):
        self.ags("platform stores create", body={"title": DATA["store"]["title"]})
        self.add_sword()
        self.ags.selected = self.ags.changes[-1:]  # AGS keeps what someone selected earlier.
        self.assertIn("sword. They stay unpublished", self.run_main())
        self.check_only_byte_pop_is_live()
        self.ags.writes.clear()
        self.assertIn("everything it needs", self.run_main())
        self.assertEqual(self.ags.writes, [])

    def test_does_not_publish_an_item_added_during_the_run(self):
        def someone_adds_it(command, body):
            if command == "platform sections create" and not any(i["sku"] == "sword" for i in self.ags.items):
                self.add_sword()
        self.ags.fail = someone_adds_it
        self.run_main()
        self.check_only_byte_pop_is_live()

    def test_stops_if_ags_also_selects_something_else(self):
        self.ags("platform stores create", body={"title": DATA["store"]["title"]})
        self.add_sword()
        self.ags.also_selects = "sword"
        with self.assertRaisesRegex(SetupError, "without sword"):
            self.run_main()
        self.assertEqual((self.ags.live_items, self.ags.selected), ([], []))

    def test_leaves_an_unpublished_delete_of_others(self):
        self.run_main()
        self.ags.live_items.append({"sku": "sword"})
        self.ags.changes.append(change("sword", "sku", "DELETE"))
        self.assertIn("everything it needs", self.run_main())
        self.assertIn({"sku": "sword"}, self.ags.live_items)

    def test_stops_at_unpublished_edits_of_byte_pop_items(self):
        self.run_main()
        self.ags.writes.clear()
        hammer = next(i for i in self.ags.items if i["sku"] == "bytepop_hammer")
        for action, edit in (("UPDATE", lambda: hammer.update(regionData="cheaper")),
                             ("DELETE", lambda: self.ags.items.remove(hammer))):
            with self.subTest(action):
                edit()
                self.ags.changes = [change("bytepop_hammer", "sku", action)]
                with self.assertRaisesRegex(SetupError, f"bytepop_hammer .{action}"):
                    self.run_main()
        self.assertEqual(self.ags.writes, [])

    def test_reads_every_page_of_the_changes(self):
        self.run_main()
        self.ags.items[0]["regionData"] = "cheaper"
        self.ags.changes = [change(f"sword{n}", "sku") for n in range(150)] + [change(self.ags.items[0]["sku"], "sku", "UPDATE")]
        with self.assertRaisesRegex(SetupError, self.ags.items[0]["sku"]):
            self.run_main()

    def test_continues_after_adding_a_bundle_to_a_published_store(self):
        self.run_main()
        for items in (self.ags.items, self.ags.live_items):
            items[:] = [i for i in items if i["sku"] != "bytepop_starter_bundle"]
        for step in ("unselect-all", "select", "publish-selected"):
            self.ags.fail = lambda command, body: 1 if command == f"platform catalog-changes {step}" else None
            with self.assertRaises(SetupError):
                self.run_main()
        self.assertIn(("bytepop_hammer", "UPDATE"), [(c.get("sku"), c["action"]) for c in self.ags.changes])
        self.ags.fail = None
        self.run_main()
        self.assertIn("bytepop_starter_bundle", {i["sku"] for i in self.ags.live_items})

    def test_keeps_existing_level_requirement(self):
        self.run_main()
        item = next(i for i in self.ags.items if i["sku"] == "bytepop_starter_bundle")
        item["purchaseCondition"] = {"mine": True}
        self.run_main()
        self.assertEqual(item["purchaseCondition"], {"mine": True})

    def test_creates_a_client_when_there_is_no_usable_one(self):
        self.ags.data["clients"][0]["redirectUri"] = "http://127.0.0.1:8080"
        self.run_main()
        made = self.ags.data["clients"][1]
        self.assertEqual((made["oauthClientType"], made["secret"]), ("Public", ""))
        self.assertEqual(self.read("AccelByteSDKOAuthConfig.json")["Default"]["ClientId"], made["clientId"])

    def test_turns_device_login_on_but_not_off(self):
        self.ags.device = {"IsActive": False, "RedirectUri": "x"}
        self.run_main()
        self.assertEqual(self.ags.device, {"IsActive": True, "RedirectUri": "x"})

    def test_keeps_a_copy_of_other_sdk_config(self):
        old = '{"Default": {"Namespace": "old", "BaseUrl": "https://old.test"}}'
        (self.resources / "AccelByteSDKConfig.json").write_text(old, encoding="utf-8")
        self.assertIn("a copy of the old one is kept", self.run_main())
        copies = list(self.resources.glob("AccelByteSDKConfig.json.*~"))
        self.assertEqual([c.read_text(encoding="utf-8") for c in copies], [old])

    def test_keeps_the_google_setting_only_in_the_same_namespace(self):
        self.run_main()
        sdk, oauth = self.read("AccelByteSDKConfig.json"), self.resources / "AccelByteSDKOAuthConfig.json"
        for namespace, old, kept in ((NAMESPACE, {"ClientId": "old"}, {"GoogleWebClientId": "google"}),
                                     (NAMESPACE, {"ClientId": "c1", "ClientSecret": "x"}, {"GoogleWebClientId": "google"}),
                                     ("another", {"ClientId": "old"}, {})):
            with self.subTest(namespace=namespace, old=old):
                sdk["Default"]["Namespace"] = namespace
                (self.resources / "AccelByteSDKConfig.json").write_text(json.dumps(sdk), encoding="utf-8")
                oauth.write_text(json.dumps({"Default": {**old, "GoogleWebClientId": "google"}}), encoding="utf-8")
                self.run_main()
                self.assertEqual(self.read(oauth.name)["Default"], {"ClientId": "c1", "ClientSecret": "", **kept})

    def test_keeps_store_products_and_privacy_link_of_a_connected_game(self):
        self.run_main()
        self.deployment.write_text(json.dumps({**self.read("BytePopDeployment.json"), "appleProducts": ["mine"],
                                               "privacyPolicyUrl": "https://mine.test"}), encoding="utf-8")
        self.run_main()
        self.assertEqual(self.read("BytePopDeployment.json")["privacyPolicyUrl"], "https://mine.test")
        self.assertEqual(self.read("BytePopDeployment.json")["appleProducts"], ["mine"])

    def test_refuses_wrong_namespaces_and_urls(self):
        for namespace in ("", "My Studio", setup_ags.ACCELBYTE_NAMESPACE):
            with self.assertRaises(SetupError):
                setup_ags.check_namespace(namespace)
        for url in ("http://ags.test", "https://", "https://user:pass@ags.test"):
            with self.assertRaises(SetupError):
                setup_ags.check_base_url(url)
        self.assertEqual(setup_ags.check_base_url("ags.test/admin/"), "https://ags.test")
        self.ags.parent = ""
        with self.assertRaisesRegex(SetupError, "game namespace"):
            self.run_main()


class UploadTests(unittest.TestCase):
    def upload(self, url, problem=None):
        ags = mock.Mock(return_value={"url": url, "contentType": "image/png", "accessUrl": "https://cdn.test/i.png"})
        with mock.patch.object(setup_ags.urllib.request, "urlopen", side_effect=problem) as self.urlopen:
            return Setup(ags, apply=True).upload_icon("hammer.png")

    def test_uploads_the_icon(self):
        icon = self.upload("https://upload.test/secret")[0]
        self.assertEqual(self.urlopen.call_args.args[0].method, "PUT")
        self.assertEqual((icon["width"], icon["height"], icon["smallImageUrl"]), (100, 100, "https://cdn.test/i.png"))

    def test_uploads_only_to_https(self):
        for url in ("file:///C:/secret", "http://upload.test/secret"):
            with self.assertRaises(SetupError) as problem:
                self.upload(url)
            self.urlopen.assert_not_called()
            self.assertNotIn("secret", str(problem.exception))

    def test_explains_missing_certificates_on_a_mac(self):
        for reason, message in ((ssl.SSLCertVerificationError("failed"), "Install Certificates"), ("offline", "URLError")):
            with self.assertRaisesRegex(SetupError, message):
                self.upload("https://upload.test/secret", setup_ags.urllib.error.URLError(reason))


class AgsTests(unittest.TestCase):
    def run_cli(self, code=0, out="{}"):
        with mock.patch.object(shutil, "which", return_value="ags"), \
                mock.patch.dict("os.environ", {"AGS_BASE_URL": "https://other.test", "AGS_CLIENT_SECRET": "hidden"}), \
                mock.patch.object(setup_ags.subprocess, "run") as run:
            run.return_value = mock.Mock(returncode=code, stdout=out, stderr="")
            setup_ags.Ags(NAMESPACE, URL)("platform stores list")
            return run.call_args

    def test_uses_its_own_profile_and_ignores_ags_variables(self):
        call = self.run_cli()
        self.assertIn(f"bytepop-{NAMESPACE}", call.args[0])
        self.assertFalse([k for k in call.kwargs["env"] if k.startswith("AGS_")])

    def test_reports_the_refused_step(self):
        with self.assertRaisesRegex(CliError, "ags platform stores list\nno permission"):
            self.run_cli(1, "no permission")

    def test_tells_where_to_get_the_cli(self):
        with mock.patch.object(shutil, "which", return_value=None), self.assertRaisesRegex(SetupError, "accelbyte-ags-cli"):
            setup_ags.Ags(NAMESPACE, URL)


if __name__ == "__main__":
    unittest.main()
