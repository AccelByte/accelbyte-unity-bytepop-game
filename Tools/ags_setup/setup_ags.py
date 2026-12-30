"""Creates what Byte Pop needs in your AGS namespace, using the AGS CLI.

It shows what is missing and asks before it changes anything. It never deletes or
changes existing game data, so you can run it again at any time.

  setup_ags.bat                 Windows
  bash setup_ags.sh             macOS and Linux
  setup_ags.bat --preview       only show what is missing
"""
from __future__ import annotations

import argparse
import json
import os
import re
import shutil
import ssl
import subprocess
import sys
import tempfile
import time
import urllib.request
import uuid
from datetime import datetime, timedelta, timezone
from pathlib import Path
from urllib.parse import urlsplit

HERE = Path(__file__).resolve().parent
RESOURCES = HERE.parents[1] / "Assets" / "Resources"
DATA = json.loads((HERE / "game_data.json").read_text(encoding="utf-8"))
CLI_URL = "https://github.com/AccelByte/accelbyte-ags-cli/releases/latest"
GAME_CLIENT = "Byte Pop Game Client"
REDIRECT = "http://127.0.0.1"
ACCELBYTE_NAMESPACE = "gamedevex-bytepop"  # AccelByte's own Byte Pop. Don't change it by accident.
NOT_SIGNED_IN, API_ERROR = 2, 3  # AGS CLI exit codes


class SetupError(Exception):
    """A problem to show to the user without a stack trace."""


class CliError(SetupError):
    def __init__(self, command: str, code: int, output: str):
        super().__init__(f"AGS refused this step: ags {command}\n{output}")
        self.code = code
        # The exit code is the same for every AGS error, such as a missing permission.
        self.not_found = code == API_ERROR and "not found" in output.lower()


class Ags:
    """Runs AGS CLI commands with a profile of its own, so your other CLI profiles stay as they are."""

    def __init__(self, namespace: str, base_url: str):
        self.namespace, self.base_url = namespace, base_url
        self.profile = f"bytepop-{namespace}"
        self.exe = shutil.which("ags")
        if not self.exe:
            raise SetupError(f"The AGS CLI is not installed. Get it here, then run this again:\n  {CLI_URL}")
        # These variables would override the profile and could send the changes to another namespace.
        blocked = ("PROFILE", "BASE_URL", "NAMESPACE", "CLIENT_ID", "CLIENT_SECRET", "ACCESS_TOKEN", "REFRESH_TOKEN")
        self.env = {k: v for k, v in os.environ.items() if k not in {f"AGS_{name}" for name in blocked}}

    def __call__(self, command: str, *options: str, body: dict | None = None):
        args = [self.exe, *command.split(), *options, "--namespace", self.namespace,
                "--profile", self.profile, "--format", "json", "--no-input"]
        with tempfile.TemporaryDirectory() as folder:
            if body is not None:
                request = Path(folder) / "request.json"
                request.write_text(json.dumps(body), encoding="utf-8")
                args += ["--json", f"@{request}"]
            run = subprocess.run(args, capture_output=True, text=True, encoding="utf-8", env=self.env)
        if run.returncode:
            raise CliError(command, run.returncode, (run.stdout.strip() or run.stderr.strip()))
        try:
            return json.loads(run.stdout) if run.stdout.strip() else {}
        except json.JSONDecodeError:
            raise SetupError(f"Could not read the answer of: ags {command}") from None

    def rows(self, command: str, *options: str) -> list[dict]:
        result = self(command, *options)
        return result if isinstance(result, list) else result.get("data") or []

    def all_rows(self, command: str, *options: str) -> list[dict]:
        """Reads every page of a long list."""
        result = []
        while page := self.rows(command, *options, "--limit", "100", "--offset", str(len(result))):
            result += page
        return result

    def signed_in(self) -> bool:
        run = subprocess.run([self.exe, "auth", "status", "--profile", self.profile, "--format", "json"],
                             capture_output=True, text=True, encoding="utf-8", env=self.env)
        try:
            status = json.loads(run.stdout)
        except json.JSONDecodeError:
            return False
        status = status.get("data", status)
        if (status.get("base_url") or "").rstrip("/") != self.base_url:
            return False
        try:  # The CLI renews an expired sign-in by itself when it can, so try a real call.
            self("basic namespaces get")
        except CliError as error:
            return error.code != NOT_SIGNED_IN
        return True

    def sign_in(self) -> None:
        if self.signed_in():
            return
        print("Signing in with the AGS CLI. Finish it in your browser.\n")
        subprocess.run([self.exe, "auth", "login", "--profile", self.profile, "--base-url", self.base_url,
                        "--namespace", self.namespace], env=self.env)
        if not self.signed_in():
            raise SetupError("The AGS CLI is not signed in. Nothing was changed.")


class Setup:
    """Compares the namespace with game_data.json. With apply it also creates what is missing."""

    def __init__(self, ags: Ags, apply: bool):
        self.ags, self.apply = ags, apply
        self.todo: list[str] = []
        self.warnings: list[str] = []
        self.existing = 0
        self.client_id = ""
        self.challenge_start = ""

    def run(self) -> "Setup":
        self.login_methods()
        self.currency()
        self.statistics()
        self.store()
        self.reward()
        self.challenges()
        self.event_panels()
        self.featured_event()
        return self

    def need(self, label: str) -> None:
        """Notes something that is missing. During a real run it also prints it."""
        self.todo.append(label)
        if self.apply:
            print(f"  {label}")

    def create(self, label: str, command: str, *options: str, body: dict | None = None) -> dict:
        self.need(f"create {label}")
        return self.ags(command, *options, body=body) if self.apply else {}

    def get(self, command: str, *options: str) -> dict | None:
        """Reads one object, or None if AGS doesn't have it."""
        try:
            return self.ags(command, *options)
        except CliError as error:
            if not error.not_found:
                raise
            return None

    def found(self, thing) -> bool:
        self.existing += bool(thing)
        return bool(thing)

    # Login

    def login_methods(self) -> None:
        clients = [c for c in self.ags.rows("iam clients list", "--limit", "100")
                   if c.get("oauthClientType") == "Public" and REDIRECT in (c.get("redirectUri") or "").split(",")]
        client = next((c for name in (GAME_CLIENT, "Default Game Client") for c in clients
                       if c.get("clientName") == name), None)
        if self.found(client):
            self.client_id = client["clientId"]
        else:
            self.client_id = uuid.uuid4().hex
            self.create(f"public IAM client '{GAME_CLIENT}'", "iam clients create", body={
                "clientId": self.client_id, "clientName": GAME_CLIENT, "namespace": self.ags.namespace,
                "oauthClientType": "Public", "secret": "", "redirectUri": REDIRECT, "baseUri": "", "audiences": [],
                "clientPlatform": "", "clientPermissions": [], "skipLoginQueue": False,
                "description": "Used by the Byte Pop game."})

        platform = ("--platform-id", "device")
        device = self.get("iam platform-credentials get", *platform)
        if device is None:
            self.create("Device ID login method", "iam platform-credentials create", *platform,
                        body={"IsActive": True, "RedirectUri": REDIRECT})
        elif not device.get("IsActive"):
            self.need("turn on the Device ID login method")
            if self.apply:
                self.ags("iam platform-credentials update", *platform, body={"IsActive": True})
        else:
            self.existing += 1

    # Statistics

    def statistics(self) -> None:
        stats = {s["statCode"]: s for s in self.ags.rows("social stat-definitions list", "--limit", "100")}
        for stat in DATA["statistics"]:
            code = stat["code"]
            if self.found(stats.get(code)):
                if stats[code].get("setBy") != "CLIENT":
                    self.warnings.append(f"Statistic {code} is not updated by the client. Change 'Set by' to Client.")
                continue
            self.create(f"statistic {code}", "social stat-definitions create", body={
                "statCode": code, "name": code, "description": "Byte Pop statistic", "defaultValue": 0, "minimum": 0,
                "maximum": 1000000, "incrementOnly": stat["incrementOnly"], "setBy": "CLIENT", "setAsGlobal": False,
                "visibility": "SHOWALL"})

        cycle, reset = DATA["cycle"], DATA["weeklyReset"]
        have = next((c for c in self.ags.rows("social stat-cycles list", "--limit", "100")
                     if c.get("name") == cycle["name"]), None)
        if not self.found(have):
            have = self.create(f"weekly cycle {cycle['name']}", "social stat-cycles create", body={
                "name": cycle["name"], "cycleType": "WEEKLY", "resetDay": reset["day"], "resetTime": reset["time"],
                "start": utc(datetime.now(timezone.utc))})
        self.cycle_id = have.get("id", "")
        missing = [code for code in cycle["statistics"]
                   if not self.cycle_id or self.cycle_id not in (stats.get(code, {}).get("cycleIds") or [])]
        if missing:
            self.need(f"add {len(missing)} statistics to {cycle['name']}")
            if self.apply:
                self.ags("social stat-cycles bulk-add", "--cycle-id", self.cycle_id, body={"statCodes": missing})

    # Store

    def currency(self) -> None:
        currency = DATA["currency"]
        have = next((c for c in self.ags.rows("platform currencies list")
                     if c.get("currencyCode") == currency["code"]), None)
        if self.found(have):
            if have.get("currencyType") != "VIRTUAL":
                raise SetupError(f"The currency {currency['code']} exists, but it is not virtual. Use another namespace.")
            return
        self.create(f"currency {currency['code']}", "platform currencies create", body={
            "currencyCode": currency["code"], "currencySymbol": "Coin", "currencyType": "VIRTUAL", "decimals": 0,
            "localizationDescriptions": {DATA["store"]["language"]: currency["name"]}})

    def store(self) -> None:
        store = DATA["store"]
        stores = self.ags.rows("platform stores list")
        published = next((s for s in stores if s.get("published")), None)
        draft = next((s for s in stores if s.get("title") == store["title"] and not s.get("published")), None)
        steps_before, waiting = len(self.todo), []
        if draft:
            waiting = self.check_store(draft["storeId"], published)
        elif published:
            raise SetupError("This namespace already has another published store. Publishing the Byte Pop Shop "
                             "would replace it. Use an empty namespace.")

        if not self.found(draft):
            draft = self.create(f"store '{store['title']}'", "platform stores create", body={
                "title": store["title"], "defaultLanguage": store["language"], "supportedLanguages": [store["language"]],
                "defaultRegion": store["region"], "supportedRegions": [store["region"]]})
        self.in_store = ("--store-id", draft.get("storeId", ""))

        if not self.found(any(c.get("categoryPath") == store["category"]
                              for c in self.in_draft("platform categories list"))):
            self.create(f"category {store['category']}", "platform categories create", *self.in_store, body={
                "categoryPath": store["category"], "localizationDisplayNames": {store["language"]: store["title"]}})
        self.items()
        self.shop_display()

        if waiting or not published or len(self.todo) > steps_before:
            self.need("publish the Byte Pop items")
            if self.apply:
                self.publish()

    def publish(self) -> None:
        """Publishes only the Byte Pop changes. Everything else in the draft stays unpublished."""
        ours = [c["changeId"] for c in self.unpublished(self.in_store[1])[0]]
        self.ags("platform catalog-changes unselect-all", *self.in_store)  # AGS keeps old selections.
        for change in ours:
            self.ags("platform catalog-changes select", *self.in_store, "--change-id", change)
        # AGS also selects what a change depends on.
        others = self.unpublished(self.in_store[1], "--selected", "true")[1]
        if others:
            self.ags("platform catalog-changes unselect-all", *self.in_store)
            raise SetupError(f"AGS can't publish the Byte Pop items without {change_name(others[0])}, which isn't from "
                             "this script. Publish or discard it in the Admin Portal, then run this again.")
        self.ags("platform catalog-changes publish-selected", *self.in_store)

    def unpublished(self, store_id: str, *options: str) -> tuple[list[dict], list[dict]]:
        """The draft's unpublished changes: those with a Byte Pop name, and all others."""
        names = {DATA["store"]["title"], DATA["store"]["category"], DATA["display"]["name"],
                 *(s["name"] for s in DATA["sections"]), *(i["sku"] for i in DATA["items"])}
        changes = self.ags.all_rows("platform catalog-changes list", "--store-id", store_id, *options,
                                    "--sort-by", "createdAt:asc")
        return [c for c in changes if change_name(c) in names], [c for c in changes if change_name(c) not in names]

    def in_draft(self, command: str, *options: str) -> list[dict]:
        """Lists something in the draft store. A preview has no store to read before it is created."""
        return self.ags.rows(command, *self.in_store, *options) if self.in_store[1] else []

    def check_store(self, store_id: str, published: dict | None) -> list[dict]:
        """Returns the Byte Pop changes to publish. Stops at edits of them that this script didn't make."""
        ours, others = self.unpublished(store_id)
        in_draft = {i.get("sku"): i for i in self.item_rows(store_id)}
        live = {i.get("sku"): i for i in self.item_rows(published["storeId"])} if published else {}

        def same_as_live(sku: str) -> bool:
            # AGS changes these two by itself when an item is added to a bundle.
            draft, public = ({k: v for k, v in store.get(sku, {}).items() if k not in ("updatedAt", "boundItemIds")}
                             for store in (in_draft, live))
            return bool(draft) and draft == public

        for change in ours:
            # This script only creates. AGS also lists the items inside a new bundle or section as updated.
            action = change.get("action")
            if not (action == "CREATE" or action == "UPDATE" and same_as_live(change.get("sku"))):
                raise SetupError(f"The draft store has an unpublished change that isn't from this script: "
                                 f"{change_name(change)} ({action}). Publish or discard it in the Admin Portal, "
                                 "then run this again.")
        other_names = [change_name(c) for c in others]
        foreign = [sku for sku in live if sku not in in_draft and sku not in other_names]
        if foreign:
            raise SetupError(f"The published store sells items that the Byte Pop Shop doesn't have, such as "
                             f"{foreign[0]}. Use an empty namespace.")
        if others:
            self.warnings.append("The draft store has unpublished changes that aren't from this script, such as "
                                 f"{other_names[0]}. They stay unpublished.")
        return ours

    def item_rows(self, store_id: str) -> list[dict]:
        return self.ags.all_rows("platform items list", "--api-version", "v2", "--store-id", store_id)

    def items(self) -> None:
        store = DATA["store"]
        self.item_ids = {i.get("sku"): i["itemId"] for i in (self.item_rows(self.in_store[1]) if self.in_store[1] else [])}
        for item in DATA["items"]:
            sku = item["sku"]
            is_new = not self.found(self.item_ids.get(sku))
            if is_new:
                self.item_ids[sku] = self.create(f"item {sku}", "platform items create", *self.in_store,
                                                 body=self.item_body(item)).get("itemId", "")
            if "level" in item:
                self.level_requirement(item, is_new)

    def item_body(self, item: dict) -> dict:
        store, currency = DATA["store"], DATA["currency"]["code"]
        text = {key: item[key] for key in ("title", "description") if key in item}
        body = {"name": item["title"], "sku": item["sku"], "categoryPath": store["category"], "status": "ACTIVE",
                "itemType": item["type"], "entitlementType": "CONSUMABLE", "listable": True, "purchasable": True,
                "localizations": {store["language"]: text}, "images": self.upload_icon(item["image"]),
                "regionData": {store["region"]: [{"price": item.get("price", 0), "currencyCode": currency,
                                                  "currencyNamespace": self.ags.namespace, "currencyType": "VIRTUAL"}]}}
        if item["type"] == "INGAMEITEM":
            body.update(useCount=1, stackable=True)
        elif item["type"] == "COINS":  # Used by the reward, the challenge and the bundles. Players can't buy it.
            body.update(useCount=1, targetCurrencyCode=currency, listable=False, purchasable=False)
        elif item["type"] == "BUNDLE":
            parts = {self.item_ids[sku]: quantity for sku, quantity in item["contains"].items()}
            body.update(entitlementType="DURABLE", itemIds=list(parts), itemQty=parts, sectionExclusive=True)
        return body

    def upload_icon(self, file: str) -> list[dict]:
        if not self.apply:
            return []
        data = (HERE / "images" / file).read_bytes()
        target = self.ags("basic files generate-upload-url", "--folder", "assets", "--file-type", "png")
        self.upload(file, data, target, target["contentType"])
        width, height = (int.from_bytes(data[at:at + 4], "big") for at in (16, 20))  # PNG header
        return [{"as": "icon", "caption": file, "width": width, "height": height,
                 "imageUrl": target["accessUrl"], "smallImageUrl": target["accessUrl"]}]

    def upload(self, file: str, data: bytes, target: dict, content_type: str) -> None:
        # The upload link allows writing, so it must not appear in any message.
        if not target["url"].startswith("https://"):
            raise SetupError(f"AGS returned an upload link for {file} that isn't https. Nothing was uploaded.")
        request = urllib.request.Request(target["url"], data=data, method="PUT",
                                         headers={"Content-Type": content_type})
        try:
            # The link comes from AGS and is https, checked above.
            # nosemgrep
            urllib.request.urlopen(request, timeout=60).close()
        except OSError as error:
            if isinstance(getattr(error, "reason", None), ssl.SSLCertVerificationError):
                raise SetupError(f"Could not upload {file}, because Python could not check the server's certificate. "
                                 "On a Mac with Python from python.org, open its folder in Applications and run "
                                 "'Install Certificates.command'. Then run this again to continue.") from None
            raise SetupError(f"Could not upload {file} ({type(error).__name__}). Run this again to continue.") from None

    def level_requirement(self, item: dict, is_new: bool) -> None:
        """Sells the item only to players below, or from, a level."""
        where = ("--item-id", self.item_ids[item["sku"]], *self.in_store)
        if not is_new and self.ags("platform items get", *where, "--active-only", "false").get("purchaseCondition"):
            return
        level = item["level"]
        self.need(f"set the level requirement of {item['sku']}")
        if self.apply:
            self.ags("platform items update-purchase-condition", *where, body={"purchaseCondition": {"conditionGroups": [{
                "operator": "and", "predicates": [{
                    "name": f"Current level {level['comparison']} {level['value']}",
                    "predicateType": "StatisticCodePredicate", "code": DATA["levelStatistic"],
                    "comparison": level["comparison"], "value": str(level["value"])}]}]}})

    def shop_display(self) -> None:
        language, display = DATA["store"]["language"], DATA["display"]
        view = next((v for v in self.in_draft("platform views list") if v.get("name") == display["name"]), None)
        if not self.found(view):
            view = self.create(f"shop display {display['name']}", "platform views create", *self.in_store, body={
                "name": display["name"], "displayOrder": 1, "localizations": {language: {"title": display["title"]}}})

        have = {s.get("name") for s in self.in_draft("platform sections list", "--limit", "100")}
        now = datetime.now(timezone.utc)
        for order, section in enumerate(DATA["sections"], 1):
            if self.found(section["name"] in have):
                continue
            rotation = {"rotationType": "NONE"}
            start = now
            if "rotateDays" in section:  # Start on Monday, so the item changes together with the weekly challenge.
                start = next_monday(now) - timedelta(days=7)
                rotation = {"rotationType": "FIXED_PERIOD", "fixedPeriodRotationConfig": {
                    "duration": section["rotateDays"] * 24 * 60, "itemCount": 1, "rule": "LOOP", "backfillType": "NONE"}}
            self.create(f"shop section {section['name']}", "platform sections create", *self.in_store, body={
                "name": section["name"], "viewId": view.get("viewId", ""), "active": True, "displayOrder": order,
                "startDate": utc(start), "endDate": utc(now + timedelta(days=3650)), **rotation,
                "items": [{"id": self.item_ids[sku]} for sku in section["items"]],
                "localizations": {language: {"title": section["title"]}}})

    # Reward, challenges and events

    def reward(self) -> None:
        reward = DATA["reward"]
        if self.found(any(r.get("rewardCode") == reward["code"]
                          for r in self.ags.rows("platform rewards list", "--limit", "100"))):
            return
        self.create(f"reward {reward['code']}", "platform rewards create", body={
            "rewardCode": reward["code"], "description": reward["description"], "eventTopic": "statistic",
            "maxAwarded": -1, "maxAwardedPerUser": -1, "rewardConditions": [{
                "eventName": "statItemUpdated", "conditionName": "Higher completed level",
                "condition": f'$.[?(@.statCode == "{reward["statistic"]}" && @.inc > 0)]',
                "rewardItems": [{"identityType": "ITEM_ID", "itemId": self.item_ids[reward["item"]],
                                 "quantity": reward["quantity"]}]}]})

    def challenges(self) -> None:
        """The weekly challenge, and one event for each of its goals."""
        weekly = DATA["challenge"]
        self.existing_challenges = {c.get("code"): c for c in self.ags.rows("challenge challenges list", "--limit", "100")}
        self.challenge(weekly, weekly["goals"])
        weekly_start = self.challenge_start
        for goal in weekly["goals"]:
            self.challenge(goal, [goal])
        self.challenge_start = weekly_start

    def challenge(self, challenge: dict, goals: list[dict]) -> None:
        reset = DATA["weeklyReset"]
        code = ("--challenge-code", challenge["code"])
        have_goals: set[str] = set()
        if self.found(challenge["code"] in self.existing_challenges):
            have_goals = {g.get("code") for g in self.ags.rows("challenge goals list", *code, "--limit", "100")}
        else:
            # The goals must exist before the challenge starts, so leave some time to create them.
            now = datetime.now(timezone.utc)
            body = {"code": challenge["code"], "name": challenge["name"], "description": challenge["description"],
                    "startDate": utc(now + timedelta(seconds=90)), "rotation": "WEEKLY", "assignmentRule": "RANDOMIZED",
                    "activeGoalsPerRotation": 1, "goalsVisibility": "PERIODONLY", "randomizedPerRotation": True,
                    "resetConfig": {"resetDay": reset["day"], "resetTime": reset["time"]}}
            self.challenge_start = "in about two minutes"
            label = f"challenge {challenge['code']}"
            try:
                self.create(label, "challenge challenges create", body=body)
            except CliError:
                body["startDate"] = utc(next_monday(now))
                self.challenge_start = "next Monday, 00:00 UTC"
                self.ags("challenge challenges create", body=body)

        for goal in goals:
            if self.found(goal["code"] in have_goals):
                continue
            self.create(f"goal {goal['name']} of {challenge['code']}", "challenge goals create", *code, body={
                "code": goal["code"], "name": goal["name"], "description": goal["description"], "isActive": True,
                "requirementGroups": [{"operator": "AND", "predicates": [{
                    "parameterType": "STATISTIC_CYCLE", "parameterName": goal["statistic"], "statCycleId": self.cycle_id,
                    "matcher": "GREATER_THAN_EQUAL", "targetValue": goal["target"]}]}],
                "rewards": [{"type": "ENTITLEMENT", "itemId": DATA["challenge"]["rewardItem"], "itemName": "Byte Coin",
                             "qty": goal["coins"]}]})

        # AGS picks the goal of later weeks by itself, but not of the first one. Without a goal, the card stays empty.
        if not (have_goals and self.week_has_goal(self.existing_challenges[challenge["code"]])):
            self.need(f"pick the first goal of {challenge['code']}")
            if self.apply:
                self.ags("challenge challenges randomize", *code)

    def week_has_goal(self, challenge: dict) -> bool:
        """Looks at the current week, or at the first one if the challenge hasn't started. AGS plans the next week early."""
        week = max(utc(datetime.now(timezone.utc)), challenge["startDate"])
        weeks = self.ags.rows("challenge schedules list", "--challenge-code", challenge["code"], "--date-time", week)
        return any(w["startTime"] <= week < w["endTime"] for w in weeks)

    def event_panels(self) -> None:
        """The card image of each event. The weekly challenge shows the image of its current goal."""
        for goal in DATA["challenge"]["goals"]:
            key = ("--key", goal["code"])
            panel = self.get("cloud-save game-files get", *key)
            # A run that stopped before the upload leaves a file without an image.
            if self.found(panel and (panel.get("binary_info") or {}).get("url")):
                continue
            self.need(f"add the card image of {goal['code']}")
            if not self.apply:
                continue
            if panel is None:  # The game ignores images that players could write.
                self.ags("cloud-save game-files create", body={"key": goal["code"], "file_type": "png", "set_by": "SERVER"})
            file = f"panels/{goal['code']}.png"
            target = self.ags("cloud-save game-files generate-upload-url", *key, body={"file_type": "png"})
            self.upload(file, (HERE / "images" / file).read_bytes(), target, "image/png")
            self.ags("cloud-save game-files update", *key,
                     body={"content_type": "image/png", "file_location": target["file_location"]})

    def featured_event(self) -> None:
        """Chooses what the card shows. Only the server can change it."""
        featured = DATA["featuredEvent"]
        key = ("--key", featured["record"])
        if not self.found(self.get("cloud-save game-records get", *key)):
            # The CLI's "create" takes no value. This one also refuses to replace a record that was just made.
            self.create(f"game record {featured['record']}", "cloud-save game-records update-concurrent", *key,
                        body={"value": {"event": featured["challenge"]}, "set_by": "SERVER",
                              "updatedAt": utc(datetime.now(timezone.utc))})


class GameConfig:
    """The three files that connect the game to the namespace."""

    def __init__(self, folder: Path, namespace: str, base_url: str):
        self.sdk, self.oauth = folder / "AccelByteSDKConfig.json", folder / "AccelByteSDKOAuthConfig.json"
        self.deployment = folder / "BytePopDeployment.json"
        self.namespace, self.base_url = namespace, base_url

    def sdk_content(self) -> dict:
        return {"Default": {"Namespace": self.namespace, "BaseUrl": self.base_url, "EnableDebugLog": False,
                            "RandomizeDeviceId": False, "UsePlayerPrefs": False, "EnablePresenceBroadcastEvent": False,
                            "EnableClientAnalyticsEvent": False, "EnablePreDefinedEvent": False,
                            "EnableGameTelemetryStartupAutoSend": False}}

    def changes(self, client_id: str) -> dict[Path, str]:
        """New content by file. Files that are already right are left out."""
        result = {}
        sdk = read_default(self.sdk)
        if (sdk.get("Namespace"), (sdk.get("BaseUrl") or "").rstrip("/")) != (self.namespace, self.base_url):
            result[self.sdk] = to_json(self.sdk_content())
        oauth = read_default(self.oauth)
        # The game refuses to start with a client secret.
        if (oauth.get("ClientId") or oauth.get("ClientID")) != client_id or oauth.get("ClientSecret"):
            content = {"ClientId": client_id, "ClientSecret": ""}
            # Google login needs this one. It belongs to the namespace, not to the client.
            if oauth.get("GoogleWebClientId") and sdk.get("Namespace") == self.namespace:
                content["GoogleWebClientId"] = oauth["GoogleWebClientId"]
            result[self.oauth] = to_json({"Default": content})
        deployment = json.loads(self.deployment.read_text(encoding="utf-8"))
        if deployment["namespaceId"] != self.namespace:
            # Without products in App Store Connect and Google Play, phones couldn't sell the bundles. Use coins there too.
            # The privacy policy belongs to the owner of the old namespace.
            deployment.update(namespaceId=self.namespace, appleProducts=[], googleProducts=[], privacyPolicyUrl="")
            result[self.deployment] = to_json(deployment)
        return result

    def describe(self, changes: dict[Path, str]) -> list[str]:
        lines = []
        for path in changes:
            copy = path.exists() and path != self.deployment
            lines.append(f"{'replace' if copy else 'update' if path.exists() else 'write'} Assets/Resources/{path.name}"
                         + (" (a copy of the old one is kept)" if copy else ""))
        return lines

    def write(self, changes: dict[Path, str]) -> None:
        for path, content in changes.items():
            if path.exists() and path != self.deployment:  # Git ignores these two, so an old version would be lost.
                # Unity skips files that end with "~".
                shutil.copy2(path, path.with_name(f"{path.name}.{datetime.now():%Y%m%d-%H%M%S}~"))
            path.write_text(content, encoding="utf-8")


def change_name(change: dict) -> str:
    return change.get("sku") or change.get("categoryPath") or change.get("title") or "a change without a name"


def read_default(path: Path) -> dict:
    try:
        return json.loads(path.read_text(encoding="utf-8-sig")).get("Default") or {}
    except (FileNotFoundError, json.JSONDecodeError):
        return {}


def to_json(content: dict) -> str:
    return json.dumps(content, indent=2, ensure_ascii=False) + "\n"


def utc(time_: datetime) -> str:
    return time_.astimezone(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def next_monday(now: datetime) -> datetime:
    return (now + timedelta(days=7 - now.weekday())).replace(hour=0, minute=0, second=0, microsecond=0)


def ask(question: str, default: str = "") -> str:
    try:
        return input(f"{question} [{default}]: " if default else f"{question}: ").strip() or default
    except EOFError:
        return ""


def check_namespace(namespace: str) -> str:
    if not re.fullmatch(r"[a-z0-9]+(-[a-z0-9]+)*", namespace):
        raise SetupError("Enter the namespace ID from the Admin Portal, such as mystudio-bytepop.")
    if namespace == ACCELBYTE_NAMESPACE:
        raise SetupError(f"{namespace} is AccelByte's own Byte Pop namespace. Use your own one.")
    return namespace


def check_base_url(url: str) -> str:
    parts = urlsplit(url if "://" in url else f"https://{url}")
    if parts.scheme != "https" or not parts.hostname or parts.username:
        raise SetupError("The base URL must start with https://, such as https://mystudio-bytepop.prod.gamingservices.accelbyte.io")
    return f"https://{parts.netloc}"


def check_access(ags: Ags) -> None:
    try:
        info = ags("basic namespaces get")
    except CliError as error:
        raise SetupError(f"Could not open the namespace {ags.namespace} at {ags.base_url}. Check both, and that your "
                         f"account can use this namespace.\n{error}") from None
    if not info.get("parentNamespace"):
        raise SetupError(f"{ags.namespace} is a studio or publisher namespace. Create a game namespace in it and use that one.")


def main(arguments: list[str] | None = None) -> None:
    parser = argparse.ArgumentParser(prog="setup_ags", description="Creates what Byte Pop needs in your AGS namespace.")
    parser.add_argument("--namespace", help="your game namespace, such as mystudio-bytepop")
    parser.add_argument("--base-url", help="your AGS base URL")
    parser.add_argument("--preview", action="store_true", help="only show what is missing")
    options = parser.parse_args(arguments)

    namespace = check_namespace(options.namespace or ask("Namespace"))
    base_url = check_base_url(options.base_url or ask("Base URL", f"https://{namespace}.prod.gamingservices.accelbyte.io"))
    ags = Ags(namespace, base_url)
    ags.sign_in()
    check_access(ags)

    print(f"\nChecking {namespace}. This takes about a minute...")
    plan = Setup(ags, apply=False).run()
    config = GameConfig(RESOURCES, namespace, base_url)
    config_changes = config.changes(plan.client_id)
    todo = plan.todo + config.describe(config_changes)
    if plan.existing:
        print(f"{plan.existing} things exist already and stay as they are.")
    for warning in plan.warnings:
        print(f"Warning: {warning}")
    if not todo:
        print("Byte Pop has everything it needs.")
        return
    print("\nByte Pop still needs:")
    for line in todo:
        print(f"  {line}")
    if options.preview:
        print("\nPreview only. Nothing was changed.")
        return
    if ask(f"\nType {namespace} to continue") != namespace:
        raise SetupError("Stopped. Nothing was changed.")

    print("\nSetting up. This takes a few minutes.")
    done = plan
    if plan.todo:
        done = Setup(ags, apply=True).run()
        missing = Setup(ags, apply=False).run().todo
        if missing:  # AGS can need a moment before new objects show up in lists.
            time.sleep(5)
            missing = Setup(ags, apply=False).run().todo
        if missing:
            raise SetupError("AGS accepted every step, but these are still missing:\n  " + "\n  ".join(missing)
                             + "\nRun this again. If it repeats, create them in the Admin Portal.")
    config.write(config.changes(done.client_id))
    print("\nDone. Open Byte Pop in Unity, press Play and choose Login with Device ID.")
    if done.challenge_start:
        print(f"The weekly challenge starts {done.challenge_start}.")


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    try:
        main()
    except SetupError as problem:
        sys.exit(f"\n{problem}")
    except KeyboardInterrupt:
        sys.exit("\nStopped. Run this again to continue.")
