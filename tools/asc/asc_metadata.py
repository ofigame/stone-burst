"""App Store Connect mağaza bilgileri (2026-12-25, bant sürümü).

GitHub iş akışı (.github/workflows/appstore-metadata.yml) çalıştırır; anahtar GitHub gizlerinden ortam değişkeniyle gelir:
ASC_ISSUER_ID, ASC_KEY_ID, ASC_P8 (p8 metni). Yerelde anahtar yoktur.

Yaptıkları (yalnız düzenlenebilir sürümde; incelemeye GÖNDERMEZ):
1. İstenen sürümü (ör. 1.2.0) bulur; düzenlenebilir sürüm yoksa oluşturur.
2. 9 dilde sürüm metinleri: açıklama, anahtar kelimeler, yenilikler, Pazarlama URL'si.
3. 9 dilde uygulama bilgisi: ad, alt başlık.
4. Ekran görüntüleri: bütün dillerdeki eski görüntüleri siler; yeni seti yalnız ana dile yükler
   (diğer diller ana dilin görüntülerini kullanır).
--dry-run: hiçbir şey değiştirmez, ne yapılacağını yazar.
"""
import argparse
import glob
import hashlib
import json
import os
import sys
import time

import jwt
import requests

API = "https://api.appstoreconnect.apple.com/v1"
BUNDLE = "com.ofigame.stoneburst"
HERE = os.path.dirname(os.path.abspath(__file__))
EDITABLE = {"PREPARE_FOR_SUBMISSION", "DEVELOPER_REJECTED", "REJECTED", "METADATA_REJECTED", "INVALID_BINARY"}
# metin.json dil anahtarı → App Store yerel kodu
LOCALES = {"tr": "tr", "en": "en-US", "es": "es-ES", "ar": "ar-SA", "de": "de-DE", "it": "it", "fr": "fr-FR", "ja": "ja", "ko": "ko"}
SETS = {"iphone": "APP_IPHONE_67", "ipad": "APP_IPAD_PRO_3GEN_129"}

DRY = False


def token():
    key = os.environ["ASC_P8"].replace("\\n", "\n")
    now = int(time.time())
    return jwt.encode({"iss": os.environ["ASC_ISSUER_ID"], "iat": now, "exp": now + 1100, "aud": "appstoreconnect-v1"},
                      key, algorithm="ES256", headers={"kid": os.environ["ASC_KEY_ID"], "typ": "JWT"})


S = requests.Session()


def call(method, path, body=None, params=None, write=False):
    if write and DRY:
        print("  [deneme] " + method + " " + path + (" " + json.dumps(body, ensure_ascii=False)[:160] if body else ""))
        return {"data": {"id": "DRY", "attributes": {}}}
    url = path if path.startswith("http") else API + path
    r = S.request(method, url, json=body, params=params, headers={"Authorization": "Bearer " + token()}, timeout=60)
    if r.status_code >= 400:
        print("HATA " + method + " " + path + " → " + str(r.status_code) + " " + r.text[:800])
        r.raise_for_status()
    return r.json() if r.text else {}


def all_pages(path, params=None):
    out, url = [], path
    p = dict(params or {}, limit=200)
    while url:
        d = call("GET", url, params=p)
        out += d.get("data", [])
        url, p = d.get("links", {}).get("next"), None
    return out


def main():
    global DRY
    ap = argparse.ArgumentParser()
    ap.add_argument("--version", required=True)
    ap.add_argument("--dry-run", action="store_true")
    ap.add_argument("--no-screenshots", action="store_true")
    a = ap.parse_args()
    DRY = a.dry_run
    T = json.load(open(os.path.join(HERE, "metin.json"), encoding="utf-8"))
    marketing = "https://ofigame.com"

    apps = call("GET", "/apps", params={"filter[bundleId]": BUNDLE})["data"]
    if not apps:
        sys.exit("Uygulama bulunamadı: " + BUNDLE)
    app = apps[0]
    app_id, primary = app["id"], app["attributes"].get("primaryLocale")
    print("Uygulama: " + app["attributes"]["name"] + " (" + app_id + "), ana dil " + str(primary))

    # 1) Sürüm
    vers = all_pages("/apps/" + app_id + "/appStoreVersions", {"filter[platform]": "IOS"})
    for v in vers:
        print("  sürüm " + v["attributes"]["versionString"] + " · " + v["attributes"].get("appStoreState", "?"))
    ed = [v for v in vers if v["attributes"].get("appStoreState") in EDITABLE]
    if ed:
        ver = ed[0]
        if ver["attributes"]["versionString"] != a.version:
            print("Düzenlenebilir sürüm " + ver["attributes"]["versionString"] + " → " + a.version)
            call("PATCH", "/appStoreVersions/" + ver["id"], {"data": {"type": "appStoreVersions", "id": ver["id"],
                                                                     "attributes": {"versionString": a.version}}}, write=True)
    else:
        print("Yeni sürüm oluşturuluyor: " + a.version)
        ver = call("POST", "/appStoreVersions", {"data": {"type": "appStoreVersions",
                                                           "attributes": {"platform": "IOS", "versionString": a.version},
                                                           "relationships": {"app": {"data": {"type": "apps", "id": app_id}}}}},
                   write=True)["data"]
    vid = ver["id"]

    # 2) Sürüm metinleri
    locs = {} if vid == "DRY" else {l["attributes"]["locale"]: l for l in all_pages("/appStoreVersions/" + vid + "/appStoreVersionLocalizations")}
    print("Sürüm dilleri: " + ", ".join(sorted(locs)))
    for k, code in LOCALES.items():
        d = T[k]
        attrs = {"description": d["TAM"], "keywords": d["ANAHTAR"], "whatsNew": d["YENI"], "marketingUrl": marketing, "supportUrl": marketing}
        if d.get("PROMO"):
            attrs["promotionalText"] = d["PROMO"]
        if code in locs:
            lid = locs[code]["id"]
            call("PATCH", "/appStoreVersionLocalizations/" + lid,
                 {"data": {"type": "appStoreVersionLocalizations", "id": lid, "attributes": attrs}}, write=True)
            print("  ✓ metin " + code)
        else:
            r = call("POST", "/appStoreVersionLocalizations",
                     {"data": {"type": "appStoreVersionLocalizations", "attributes": dict(attrs, locale=code),
                               "relationships": {"appStoreVersion": {"data": {"type": "appStoreVersions", "id": vid}}}}}, write=True)
            locs[code] = r["data"]
            print("  + metin " + code + " (yeni dil)")

    # 3) Ad ve alt başlık (düzenlenebilir appInfo)
    infos = all_pages("/apps/" + app_id + "/appInfos")
    info = next((i for i in infos if (i["attributes"].get("appStoreState") or i["attributes"].get("state")) in EDITABLE | {"PREPARE_FOR_SUBMISSION", "READY_FOR_REVIEW"}), None)
    if not info:
        print("! Düzenlenebilir uygulama bilgisi yok; ad/alt başlık atlandı (" + ", ".join(str(i["attributes"].get("appStoreState") or i["attributes"].get("state")) for i in infos) + ")")
    else:
        ilocs = {l["attributes"]["locale"]: l for l in all_pages("/appInfos/" + info["id"] + "/appInfoLocalizations")}
        for k, code in LOCALES.items():
            attrs = {"name": T[k]["AD"], "subtitle": T[k]["ALT"]}
            if code in ilocs:
                iid = ilocs[code]["id"]
                call("PATCH", "/appInfoLocalizations/" + iid, {"data": {"type": "appInfoLocalizations", "id": iid, "attributes": attrs}}, write=True)
                print("  ✓ ad " + code)
            else:
                call("POST", "/appInfoLocalizations", {"data": {"type": "appInfoLocalizations", "attributes": dict(attrs, locale=code),
                                                               "relationships": {"appInfo": {"data": {"type": "appInfos", "id": info["id"]}}}}}, write=True)
                print("  + ad " + code)

    # 4) Ekran görüntüleri
    if a.no_screenshots or vid == "DRY":
        print("Ekran görüntüleri atlandı.")
        return
    for code, l in locs.items():
        for st in all_pages("/appStoreVersionLocalizations/" + l["id"] + "/appScreenshotSets"):
            shots = all_pages("/appScreenshotSets/" + st["id"] + "/appScreenshots")
            for s in shots:
                call("DELETE", "/appScreenshots/" + s["id"], write=True)
            if shots:
                print("  - " + code + " " + st["attributes"]["screenshotDisplayType"] + ": " + str(len(shots)) + " eski görüntü silindi")
    pl = locs.get(primary) or locs.get("en-US")
    sets = {s["attributes"]["screenshotDisplayType"]: s for s in all_pages("/appStoreVersionLocalizations/" + pl["id"] + "/appScreenshotSets")}
    for folder, dtype in SETS.items():
        files = sorted(glob.glob(os.path.join(HERE, "ss", folder, "*.jpg")))
        if not files:
            continue
        if dtype in sets:
            sid = sets[dtype]["id"]
        else:
            sid = call("POST", "/appScreenshotSets", {"data": {"type": "appScreenshotSets", "attributes": {"screenshotDisplayType": dtype},
                                                               "relationships": {"appStoreVersionLocalization": {"data": {"type": "appStoreVersionLocalizations", "id": pl["id"]}}}}}, write=True)["data"]["id"]
        ids = []
        for f in files:
            blob = open(f, "rb").read()
            r = call("POST", "/appScreenshots", {"data": {"type": "appScreenshots", "attributes": {"fileName": os.path.basename(f), "fileSize": len(blob)},
                                                          "relationships": {"appScreenshotSet": {"data": {"type": "appScreenshotSets", "id": sid}}}}}, write=True)["data"]
            for op in r["attributes"]["uploadOperations"]:
                part = blob[op["offset"]:op["offset"] + op["length"]]
                hd = {h["name"]: h["value"] for h in op.get("requestHeaders", [])}
                up = requests.request(op["method"], op["url"], data=part, headers=hd, timeout=120)
                up.raise_for_status()
            call("PATCH", "/appScreenshots/" + r["id"], {"data": {"type": "appScreenshots", "id": r["id"],
                                                                 "attributes": {"uploaded": True, "sourceFileChecksum": hashlib.md5(blob).hexdigest()}}}, write=True)
            ids.append(r["id"])
            print("  ↑ " + dtype + " " + os.path.basename(f))
        call("PATCH", "/appScreenshotSets/" + sid + "/relationships/appScreenshots",
             {"data": [{"type": "appScreenshots", "id": i} for i in ids]}, write=True)
    # Yükleme işlenmesini bekle ve durumları yaz
    time.sleep(45)
    bozuk = []
    for dtype, s in {s["attributes"]["screenshotDisplayType"]: s for s in all_pages("/appStoreVersionLocalizations/" + pl["id"] + "/appScreenshotSets")}.items():
        shots = all_pages("/appScreenshotSets/" + s["id"] + "/appScreenshots")
        st = [(x["attributes"].get("fileName"), (x["attributes"].get("assetDeliveryState") or {}).get("state")) for x in shots]
        print("Durum " + dtype + ": " + json.dumps(st, ensure_ascii=False))
        bozuk += [str(ad) + " " + str(du) for ad, du in st if du != "COMPLETE"]
    if bozuk:
        sys.exit("Apple bu görüntüleri kabul etmedi (ölçü iPhone 1290x2796, iPad 2064x2752 olmalı): " + ", ".join(bozuk))


if __name__ == "__main__":
    main()
