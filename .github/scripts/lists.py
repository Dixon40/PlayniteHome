"""Collects the lists Playnite Home shows and writes them into one small JSON file.

Usage: python lists.py <file>
A source that fails keeps its previous list. "checked" says when a list was last read successfully.
"""
import html
import json
import re
import sys
import urllib.request
import xml.etree.ElementTree as ET
from datetime import datetime, timedelta, timezone

AGENT = "PlayniteHome-lists/1 (+https://github.com/Dixon40/PlayniteHome)"
NOW = datetime.now(timezone.utc)
# Unchanged lists are written again after this time, so Home can tell a quiet list from a dead script
REFRESH = timedelta(hours=11)

PASS_LIST = ("https://catalog.gamepass.com/sigls/v3?id=06323672-b8c8-43cc-b0de-32d5a9834749"
             "&market=DE&platformContext=pc&subscriptionContext=cfq7ttc0kgq8&language=")
PASS_PRODUCTS = "https://catalog.gamepass.com/products?market=DE&hydration="
PC_PASS = "CFQ7TTC0KGQ8"
PRIME = "https://feed.eikowagenknecht.com/lootscraper_amazon_game.xml"
FREE = "https://www.gamerpower.com/api/filter?platform=steam.epic-games-store.gog.drm-free&type=game&sort-by=date"


def fetch(url, body=None):
    headers = {"User-Agent": AGENT}
    if body is not None:
        headers["Content-Type"] = "application/json"
        body = json.dumps(body).encode()
    with urllib.request.urlopen(urllib.request.Request(url, body, headers), timeout=60) as answer:
        return answer.read().decode("utf-8-sig")


def https(url):
    return url if isinstance(url, str) and url.startswith("https://") else None


def stamp(date):
    return date.strftime("%Y-%m-%dT%H:%M:%SZ")


def game_pass(language):
    # The first entry describes the list and has no id
    ids = [e["id"] for e in json.loads(fetch(PASS_LIST + language.lower())) if (e.get("id") or "").isalnum()][:40]
    if not ids:
        raise ValueError("empty list")
    # Titles and images are in one answer, the date a game joined is in the other
    details = json.loads(fetch(PASS_PRODUCTS + "MobileDetailsForConsole&language=" + language, {"Products": ids}))["Products"]
    dates = json.loads(fetch(PASS_PRODUCTS + "RemoteHighSapphire0&language=" + language, {"Products": ids}))["Products"]
    games = []
    for key in ids:
        product = details.get(key) or {}
        if product.get("ProductType") != "Game" or not product.get("ProductTitle"):
            continue  # add-ons and season passes
        image = https((product.get("ImageHero") or product.get("ImageTile") or {}).get("URI"))
        joined = ((dates.get(key) or {}).get("PassMetadataByPassProductId") or {}).get(PC_PASS) or {}
        games.append({
            "title": product["ProductTitle"],
            "added": joined.get("EntryDateUTC"),
            "url": "https://www.xbox.com/%s/games/store/x/%s" % (language, key),
            "image": image + "?w=200" if image else None,
        })
    if not games:
        raise ValueError("no games")
    return sorted(games, key=lambda g: g["added"] or "", reverse=True)[:20]


SHOPS = {"epic": "Epic Games Store", "gog": "GOG", "aga": "Amazon Games", "legacy": "Legacy Games"}


def prime():
    root = ET.fromstring(fetch(PRIME).encode())
    if not root.tag.endswith("}feed"):
        raise ValueError("not a feed")
    atom = "{http://www.w3.org/2005/Atom}"

    def date(text, name):
        match = re.search("Offer valid " + name + r":\s*(\d{4}-\d\d-\d\d \d\d:\d\d)", text)
        return datetime.strptime(match.group(1), "%Y-%m-%d %H:%M").replace(tzinfo=timezone.utc) if match else None

    games = []
    for entry in root.findall(atom + "entry"):
        content = entry.find(atom + "content")
        link = entry.find(atom + "link")
        url = https(link.get("href")) if link is not None else None
        title = re.sub(r"^Amazon Prime \([^)]*\) - ", "", (entry.findtext(atom + "title") or "").strip())
        if content is None or not url or not title:
            continue
        text = "".join(content.itertext())
        start, until = date(text, "from"), date(text, "to")
        if until and until < NOW:
            continue
        image = next((https(e.get("src")) for e in content.iter() if e.tag.endswith("img")), None)
        shop = re.search(r"/claims/[^/?]*-(epic|gog|aga|legacy)(?:[/?]|$)", url, re.I)
        games.append({
            "title": title,
            "shop": SHOPS[shop.group(1).lower()] if shop else "Prime Gaming",
            "added": stamp(start) if start else None,
            "until": stamp(until) if until else None,
            "url": url,
            # Amazon would send WebP, which Windows cannot always show
            "image": re.sub(r"\._[^/]*_\.jpg", "._SX200_.jpg", image) if image else None,
        })
    return sorted(games, key=lambda g: g["added"] or "", reverse=True)[:20]


def free():
    answer = json.loads(fetch(FREE))
    if isinstance(answer, dict):
        if "status" in answer:
            return []  # without offers there is a status object instead of a list
        raise ValueError("unexpected answer")
    games = []
    for item in answer:
        def has(field, word):
            return word.lower() in (item.get(field) or "").lower()
        if any(has("title", w) for w in ("(Android", "(iOS", "(Mobile")):
            continue
        if (has("platforms", "Android") or has("platforms", "iOS")) and not has("platforms", "PC"):
            continue
        shops = [s for s in ("Steam", "Epic Games Store", "GOG") if has("platforms", s)]
        # GamerPower lists IndieGala as DRM-free and names it only in the text
        if any(has(f, "IndieGala") for f in ("title", "description", "instructions")):
            shops = ["IndieGala"]
        url = https(item.get("open_giveaway_url"))
        if not shops or not url or not item.get("title"):
            continue
        end = item.get("end_date")
        games.append({
            "title": html.unescape(item["title"]),
            "shop": ", ".join(shops),
            "until": end if re.match(r"\d{4}-\d\d-\d\d", end or "") else None,
            "url": url,
            "image": https(item.get("thumbnail")),
        })
    return games[:20]


def main(path):
    try:
        with open(path, encoding="utf-8") as file:
            data = json.load(file)
    except (OSError, ValueError):
        data = {}
    lists = data.get("lists") or {}
    sources = {
        "gamepass-de": lambda: game_pass("de-DE"),
        "gamepass-en": lambda: game_pass("en-US"),
        "prime": prime,
        "free": free,
    }
    write, failed = False, 0
    for name, load in sources.items():
        try:
            games = load()
        except Exception as error:  # one broken source must not stop the others
            failed += 1
            print("::warning::%s: %s: %s" % (name, type(error).__name__, error))
            continue
        old = lists.get(name) or {}
        changed = old.get("games") != games
        age = NOW - datetime.fromisoformat(old["checked"].replace("Z", "+00:00")) if old.get("checked") else None
        write = write or changed or age is None or age > REFRESH
        lists[name] = {"checked": stamp(NOW), "games": games}
        print("%s: %d games%s" % (name, len(games), ", changed" if changed else ""))
        for game in games[:3]:
            print("    " + game["title"])
    if write:
        with open(path, "w", encoding="utf-8", newline="\n") as file:
            json.dump({"version": 1, "lists": lists}, file, ensure_ascii=False, indent=1)
            file.write("\n")
    print("File updated" if write else "Nothing new")
    if failed == len(sources):
        sys.exit("No source could be read")


if __name__ == "__main__":
    main(sys.argv[1])
