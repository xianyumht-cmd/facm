using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace FACM.League
{
    internal sealed class LeagueStorePrice
    {
        internal string Currency, Key;
        internal long Cost;
    }

    internal sealed class LeagueStoreEntitlement
    {
        internal string Type, Instance;
        internal LeagueStorePrice BundlePrice;
    }

    internal sealed class LeagueStoreOffer
    {
        internal string Store, StoreId, Id, Name, Category, ItemType, ItemInstance, GrantCurrencyId, GrantLootName;
        internal LeagueStorePrice[] Prices;
        internal string[] Rules;
        internal DateTimeOffset? End;
        internal bool HasPrerequisites, Complex, PurchaseShapeKnown, HasSku, HasChaseTag, TagsKnown;
        internal string[] PrerequisiteStates;
        internal long? Delta, MaxOwned;
        internal DateTimeOffset? Start;
        internal int? MaxQuantity;
        internal string[] PrerequisiteIds;
        internal LeagueStoreEntitlement[] BundleMembers;
        internal LeagueStoreOffer[] Prerequisites;
    }

    internal sealed class LeagueStoreGameItem
    {
        internal string Name;
        internal long? Id, ParentSkin;
    }

    internal sealed class LeagueStorePurchaseLine
    {
        internal LeagueStoreOffer Offer;
        internal LeagueStorePrice Price;
        internal string Name;
        internal long Balance;
        internal int Quantity = 1;
        internal long? CountBefore, OwnedContentId, OwnedLimit;
        internal string GrantWallet, GrantLoot, GrantLootId;
        internal long? GrantBefore;
        internal long GrantAmount { get { return checked(Offer.Delta.Value * Quantity); } }
        internal string[] BundleNames;
        internal bool[] BundleOwned;
        internal long EffectiveCost
        {
            get
            {
                if (LeagueStoreCatalogSource.JadeBundleOffer(Offer) && BundleOwned != null)
                    return Offer.BundleMembers.Select((x, i) => BundleOwned[i] ? 0L : x.BundlePrice.Cost).Sum();
                return BundleOwned != null && BundleOwned[0] ? 0 : Price.Cost;
            }
        }
        internal long TotalCost { get { return checked(EffectiveCost * Quantity); } }
        internal bool SameQuote(LeagueStorePurchaseLine other)
        {
            return other != null && Offer.Store == other.Offer.Store && Offer.StoreId == other.Offer.StoreId &&
                Offer.Id == other.Offer.Id && Offer.ItemType == other.Offer.ItemType && Offer.ItemInstance == other.Offer.ItemInstance &&
                Offer.GrantCurrencyId == other.Offer.GrantCurrencyId && Offer.GrantLootName == other.Offer.GrantLootName &&
                GrantWallet == other.GrantWallet && GrantLoot == other.GrantLoot && GrantLootId == other.GrantLootId && GrantBefore == other.GrantBefore &&
                Offer.MaxQuantity == other.Offer.MaxQuantity && Offer.Delta == other.Offer.Delta && Offer.Start == other.Offer.Start && Offer.End == other.Offer.End &&
                Quantity == other.Quantity && CountBefore == other.CountBefore && OwnedContentId == other.OwnedContentId && OwnedLimit == other.OwnedLimit &&
                Offer.Rules.SequenceEqual(other.Offer.Rules) && Offer.PrerequisiteIds.SequenceEqual(other.Offer.PrerequisiteIds) &&
                Offer.PrerequisiteStates.SequenceEqual(other.Offer.PrerequisiteStates) && Offer.HasSku == other.Offer.HasSku &&
                Offer.HasChaseTag == other.Offer.HasChaseTag &&
                LeagueStoreCatalogSource.SameBundle(Offer, other.Offer) &&
                (BundleOwned ?? Array.Empty<bool>()).SequenceEqual(other.BundleOwned ?? Array.Empty<bool>()) &&
                (BundleNames ?? Array.Empty<string>()).SequenceEqual(other.BundleNames ?? Array.Empty<string>()) &&
                Price.Key == other.Price.Key && Price.Currency == other.Price.Currency && Price.Cost == other.Price.Cost &&
                Name == other.Name;
        }
    }

    internal sealed class LeagueStorePurchasePlan
    {
        internal LeagueStoreOffer Offer;
        internal LeagueStorePrice Price;
        internal string Name;
        internal long Balance;
        internal LeagueStorePurchaseLine[] Lines;
        internal string Label { get { return string.Join(" + ", Lines.GroupBy(x => x.Price.Currency)
            .Select(g => g.Sum(x => x.TotalCost) + " " + LeagueStoreCatalogSource.CurrencyLabel(g.Key))) +
            (Lines[0].GrantBefore.HasValue ? " · " + Lines[0].Quantity + " 份" : Lines[0].CountBefore.HasValue ? " · " + Lines[0].Quantity + " 件" : "") +
            (LeagueStoreCatalogSource.JadeBundleOffer(Offer) ? " · 同意不可退款" : ""); } }
        internal bool SameQuote(LeagueStorePurchasePlan other)
        {
            return other != null && Lines != null && other.Lines != null && Lines.Length == other.Lines.Length &&
                Lines.Select((line, i) => line.SameQuote(other.Lines[i])).All(x => x);
        }
    }

    // Shoppefront 16.23: active stores, first purchase unit, named wallets, ownership and velocity.
    // Catalog projection only: the server's purchase-specific validation remains authoritative.
    internal static class LeagueStoreCatalogSource
    {
        internal const string DigestPath = "/lol-shoppefront/v1/store-digests";
        internal const string VelocityPath = "/lol-shoppefront/v1/velocity";
        internal const string PurchasePath = "/lol-shoppefront/v1/bulk-purchases";
        internal const string CurrencyDataPath = "/lol-game-data/assets/v1/lolcurrency.json";
        internal const int MaxEntries = 5000, MaxCurrencies = 32, MaxPrerequisites = 4, MaxQuotes = 128;
        private const int MaxJson = 12 * 1024 * 1024;
        internal static readonly string[] Stores = { "MYTHIC_SHOP", "JADE_SHOP", "JADE_BP" };

        private static readonly Dictionary<string, string> InventoryTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "f559e052-8ce5-4b09-baa8-dc36b296842b", "ACHIEVEMENT_TITLE" },
            { "bb69c4a5-35a6-423c-a61a-a1eb4ca1aae7", "SUMMONER_ICON" },
            { "d620ae7b-cf87-496c-96c5-893c99dc2791", "CHAMPION_SKIN" },
            { "7fdbb3e4-c36f-4b3c-9088-b794ff127ff3", "CHAMPION" },
            { "93b91332-509a-4848-b534-8facbdc94315", "WARD_SKIN" },
            { "5cee03fb-af16-4bc9-89f7-064b49e1233f", "EMOTE" },
            { "2a858302-542f-454c-8bfc-5dbddbc7ff8b", "NEXUS_FINISHER" },
            { "157adc5e-0434-4132-ab99-9b84ed24df2d", "EVENT_PASS" },
            { "87753db8-162d-4238-9299-ff35aae4b790", "PORTRAIT" },
            { "a093c683-eb2d-499c-a381-3ae50ddfe3c0", "REGALIA_BANNER" },
            { "59247521-1066-4b04-8540-571b7cdd373b", "JADE_RUNE_MARK" },
            { "e99cfd8c-ea02-476b-ab7e-8e22c3b8821e", "JADE_RUNE_SEAL" },
            { "1b2a667d-877c-4992-8390-bdea0d4c77c1", "JADE_RUNE_GLYPH" },
            { "9b6851d0-b44d-4a82-a1c0-512b5f4f82ec", "JADE_RUNE_QUINTESSENCE" },
            { "fee1e5cb-4d1c-4626-a883-4301c3c55cc7", "JADE_RUNE_PAGE" }
        };

        internal static string CatalogPath(string store) { return "/lol-shoppefront/v1/stores/" + store; }
        internal static string ReceiptPath(string token) { return "/lol-shoppefront/v1/purchases/" + token; }
        internal static string GameDataPath(string item) { return "/lol-game-data-inventory/v1/items/contentIds/" + item; }
        internal static string WalletPath(string currency) { return "/lol-inventory/v1/wallet/" + currency; }
        internal static string InventoryPath(string type) { return "/lol-inventory/v2/inventory/" + type; }
        internal static string StoreTitle(string store)
        {
            return store == "MYTHIC_SHOP" ? "神话商城" : store == "JADE_SHOP" ? "玉石商城" : "进度通行证商城";
        }

        private static readonly UTF8Encoding StrictInventoryUtf8 = new UTF8Encoding(false, true);

        private static object Json(byte[] bytes, bool strictUtf8 = false)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > MaxJson) return null;
            try { return new JavaScriptSerializer { MaxJsonLength = MaxJson }.DeserializeObject((strictUtf8 ? StrictInventoryUtf8 : Encoding.UTF8).GetString(bytes)); }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }
        private static object Field(Dictionary<string, object> row, string key)
        { return row != null && row.TryGetValue(key, out var value) ? value : null; }
        private static Dictionary<string, object> Obj(object value) { return value as Dictionary<string, object>; }
        private static Dictionary<string, object>[] Rows(object value, int maximum)
        {
            var rows = value as object[];
            return rows != null && rows.Length <= maximum && rows.All(x => x is Dictionary<string, object>) ?
                rows.Cast<Dictionary<string, object>>().ToArray() : null;
        }
        private static string Text(object raw, int maximum = 160)
        {
            var value = raw as string;
            return !string.IsNullOrWhiteSpace(value) && value.Length <= maximum && !value.Any(char.IsControl) ? value : null;
        }
        private static string Id(object raw)
        {
            var value = Text(raw, 128);
            return LeagueLobbyRoomService.SafeSegment(value) ? value : null;
        }
        private static long? Count(object raw)
        {
            if (raw is int && (int)raw >= 0) return (int)raw;
            if (raw is long && (long)raw >= 0 && (long)raw <= int.MaxValue) return (long)raw;
            return null;
        }
        private static string CategoryLabel(string value)
        {
            switch (value)
            {
                case "FEATURED": case "FOR_YOU": return "精选";
                case "CHAMPIONS": return "英雄";
                case "CHAMPIONS_BUNDLES": return "英雄礼包";
                case "SKINS": return "皮肤";
                case "SKINS_CHROMAS": return "炫彩";
                case "SKINS_BUNDLES": return "皮肤礼包";
                case "ACCESSORIES": return "配饰";
                case "PORTRAITS": return "头像框";
                case "ICONS": return "图标";
                case "EMOTES": return "表情";
                case "WARD_SKINS": return "守卫";
                case "GAMEPLAY": return "游戏内容";
                case "RUNES": return "符文";
                case "RUNE_PAGES": return "符文页";
                case "DAILY": return "每日";
                case "WEEKLY": return "每周";
                case "BIWEEKLY": return "双周";
                case "PATCH": return "版本";
                case "ACT": return "赛段";
                default: return null;
            }
        }
        private static string Category(object raw)
        {
            var rows = raw as object[];
            if (rows == null) return null;
            var labels = rows.Select(x => CategoryLabel(x as string)).Where(x => x != null).Distinct().Take(4).ToArray();
            return labels.Length == 0 ? null : string.Join("/", labels);
        }
        private static LeagueStorePrice[] ParsePrices(object raw)
        {
            var options = Rows(raw, 16);
            if (options == null || options.Length == 0) return null;
            var result = new List<LeagueStorePrice>();
            foreach (var option in options)
            {
                var payments = Rows(Field(option, "payments"), 16);
                if (payments == null || payments.Length != 1) return null;
                var key = Id(Field(option, "key"));
                var currency = Id(Field(payments[0], "name"));
                var cost = Count(Field(payments[0], "finalDelta"));
                if (currency == null || key == null || !cost.HasValue || result.Any(x => x.Key == key)) return null;
                result.Add(new LeagueStorePrice { Key = key, Currency = currency, Cost = cost.Value });
            }
            return result.ToArray();
        }

        private static HashSet<string> TaggedEntries(Dictionary<string, object> metadata, string prefix)
        {
            var result = new HashSet<string>(StringComparer.Ordinal);
            if (metadata == null) return result;
            var slotsRaw = Field(metadata, "slotMetadata");
            var slots = slotsRaw == null ? Array.Empty<object>() : slotsRaw as object[];
            if (slots == null || slots.Length > 512 || slots.Any(x => x != null && Obj(x) == null)) return null;
            foreach (var raw in new[] { Field(metadata, "rowMetadata") }.Concat(slots.Select(x => Field(Obj(x), "rowMetadata"))))
            {
                if (raw == null) continue;
                var rows = Obj(raw);
                if (rows == null) return null;
                foreach (var row in rows)
                {
                    var rowMetadata = Obj(row.Value);
                    if (row.Value != null && rowMetadata == null) return null;
                    var tagsRaw = Field(rowMetadata, "tags");
                    if (tagsRaw == null) continue;
                    var tags = tagsRaw as object[];
                    if (tags == null || tags.Any(x => !(x is string))) return null;
                    if (tags.Cast<string>().Any(x => x.StartsWith(prefix, StringComparison.Ordinal)))
                        result.Add(row.Key);
                }
            }
            return result;
        }

        private static LeagueStoreEntitlement[] ParseSkinBundle(Dictionary<string, object>[] units)
        {
            if (units == null || units.Length < 2 || units.Length > 16) return null;
            var items = new List<LeagueStoreEntitlement>();
            for (int i = 0; i < units.Length; i++)
            {
                var unit = units[i];
                var fulfillment = Obj(Field(unit, "fulfillment"));
                var typeId = Id(Field(fulfillment, "itemTypeId"));
                var instance = Id(Field(fulfillment, "itemId"));
                var delta = Field(fulfillment, "delta");
                if (typeId == null || !InventoryTypes.TryGetValue(typeId, out var type) ||
                    type != (i == 0 ? "CHAMPION_SKIN" : "SUMMONER_ICON") || instance == null ||
                    delta != null && Count(delta) != 1 || Field(fulfillment, "currencyId") != null ||
                    Field(fulfillment, "dropTableId") != null || Field(fulfillment, "progressionCounterId") != null ||
                    Field(fulfillment, "maxQuantity") != null && Count(Field(fulfillment, "maxQuantity")) != 1 ||
                    new[] { "LOOT_LOOT_SERVER", "LOL_TRANSFER_SERVICE" }.Contains(Field(fulfillment, "target") as string) ||
                    items.Any(x => x.Instance == instance)) return null;
                if (i > 0 && Field(unit, "paymentOptions") != null)
                {
                    var payments = Rows(Field(unit, "paymentOptions"), 16);
                    if (payments == null || payments.Length > 0 &&
                        !(ParsePrices(Field(unit, "paymentOptions"))?.All(x => x.Cost == 0) == true)) return null;
                }
                items.Add(new LeagueStoreEntitlement { Type = type, Instance = instance });
            }
            return items.ToArray();
        }

        private static bool PermanentType(string type)
        {
            return new[] { "SUMMONER_ICON", "EMOTE", "WARD_SKIN", "CHAMPION", "CHAMPION_SKIN",
                "ACHIEVEMENT_TITLE", "NEXUS_FINISHER", "PORTRAIT", "REGALIA_BANNER" }.Contains(type);
        }

        private static LeagueStoreEntitlement[] ParseJadeBundle(Dictionary<string, object>[] units)
        {
            if (units == null || units.Length < 2 || units.Length > 16) return null;
            var items = new List<LeagueStoreEntitlement>();
            foreach (var unit in units)
            {
                var fulfillment = Obj(Field(unit, "fulfillment"));
                var typeId = Id(Field(fulfillment, "itemTypeId"));
                var instance = Id(Field(fulfillment, "itemId"));
                var delta = Field(fulfillment, "delta");
                var finalDelta = Field(fulfillment, "finalDelta");
                var target = Field(fulfillment, "target");
                var prices = ParsePrices(Field(unit, "paymentOptions"));
                if (typeId == null || !InventoryTypes.TryGetValue(typeId, out var type) || !PermanentType(type) ||
                    instance == null || delta != null && Count(delta) != 1 || finalDelta != null && Count(finalDelta) != 1 ||
                    Field(fulfillment, "currencyId") != null || Field(fulfillment, "dropTableId") != null ||
                    Field(fulfillment, "progressionCounterId") != null ||
                    Field(fulfillment, "maxQuantity") != null && Count(Field(fulfillment, "maxQuantity")) != 1 ||
                    target != null && (!(target is string) || new[] { "LOOT_LOOT_SERVER", "LOL_TRANSFER_SERVICE" }.Contains((string)target)) ||
                    items.Any(x => x.Instance == instance) || prices == null || prices.Length == 0 || prices[0].Currency != "RP")
                    return null;
                items.Add(new LeagueStoreEntitlement { Type = type, Instance = instance, BundlePrice = prices[0] });
            }
            return items.ToArray();
        }

        private static bool SamePrice(LeagueStorePrice a, LeagueStorePrice b)
        {
            return a == null ? b == null : b != null && a.Key == b.Key && a.Currency == b.Currency && a.Cost == b.Cost;
        }

        internal static bool SameBundle(LeagueStoreOffer first, LeagueStoreOffer second)
        {
            var a = first.BundleMembers ?? Array.Empty<LeagueStoreEntitlement>();
            var b = second.BundleMembers ?? Array.Empty<LeagueStoreEntitlement>();
            return a.Length == b.Length && a.Select((x, i) => x.Type == b[i].Type && x.Instance == b[i].Instance && SamePrice(x.BundlePrice, b[i].BundlePrice)).All(x => x);
        }

        internal static IEnumerable<LeagueStoreEntitlement> Entitlements(LeagueStoreOffer offer)
        {
            return offer.BundleMembers ?? new[] { new LeagueStoreEntitlement { Type = offer.ItemType, Instance = offer.ItemInstance } };
        }

        internal static bool BundleFullyOwned(LeagueStoreOffer offer, Dictionary<string, HashSet<string>> ownership)
        {
            return Entitlements(offer).All(x => x.Type != null && ownership.TryGetValue(x.Type, out var ids) &&
                ids != null && ids.Contains(x.Instance));
        }

        internal static LeagueStoreOffer[] ParseCatalog(byte[] bytes, string store)
        {
            if (!Stores.Contains(store)) return null;
            var stores = Rows(Json(bytes), 128);
            if (stores == null) return null;
            var result = new List<LeagueStoreOffer>();
            var identities = new HashSet<string>(StringComparer.Ordinal);
            var skuIds = new HashSet<string>(StringComparer.Ordinal);
            var chaseIds = new HashSet<string>(StringComparer.Ordinal);
            bool tagsKnown = true;
            foreach (var record in stores)
            {
                var raw = Field(record, "displayMetadata");
                var display = Obj(raw);
                var skus = TaggedEntries(display, "sku:");
                var chase = TaggedEntries(display, "chase:");
                if (raw != null && display == null || skus == null || chase == null) tagsKnown = false;
                else { skuIds.UnionWith(skus); chaseIds.UnionWith(chase); }
            }
            foreach (var record in stores)
            {
                var storeId = Id(Field(record, "id"));
                var entries = Rows(Field(record, "catalogEntries"), MaxEntries);
                var prerequisiteRaw = Field(record, "prerequisiteCatalogEntries");
                var prerequisites = prerequisiteRaw == null ? Array.Empty<Dictionary<string, object>>() : Rows(prerequisiteRaw, MaxEntries);
                if (storeId == null || entries == null || prerequisites == null || result.Count + entries.Length > MaxEntries ||
                    entries.Length + prerequisites.Length > MaxEntries) return null;
                var recordOffers = new List<LeagueStoreOffer>();
                var display = Obj(Field(record, "displayMetadata"));
                var metadata = Obj(Field(display, "shoppefront"));

                var overrides = Obj(Field(metadata, "dataByCatalogEntry"));
                foreach (var entry in entries.Concat(prerequisites))
                {
                    var id = Id(Field(entry, "id"));
                    if (id == null || !identities.Add(storeId + "/" + id)) return null;
                    var units = Rows(Field(entry, "purchaseUnits"), 32);
                    var unit = units == null || units.Length == 0 ? null : units[0];
                    var fulfillment = Obj(Field(unit, "fulfillment"));
                    var name = Text(Field(entry, "traTitle")) ?? Text(Field(fulfillment, "name")) ?? ("商品 " + id);
                    var category = Category(Field(Obj(Field(overrides, id)), "categories")) ?? Category(Field(metadata, "categories"));
                    var itemTypeId = Id(Field(fulfillment, "itemTypeId"));
                    var itemType = itemTypeId != null && InventoryTypes.TryGetValue(itemTypeId, out var mapped) ? mapped : null;
                    var rules = Rows(Field(entry, "purchaseLimits"), 64);
                    var ruleIds = rules == null ? null : rules.Select(x => Id(Field(x, "ruleId"))).ToArray();
                    if (ruleIds != null && ruleIds.Any(x => x == null)) ruleIds = null;
                    var prereqRaw = Field(entry, "prerequisites");
                    var prereqs = prereqRaw == null ? Array.Empty<Dictionary<string, object>>() : Rows(prereqRaw, MaxPrerequisites);
                    var prereqIds = prereqs?.Select(x => Id(Field(x, "catalogEntryId"))).ToArray();
                    var prereqStates = prereqs?.Select(x => Field(x, "status") == null ? "" : Text(Field(x, "status"), 64)).ToArray();
                    if (prereqStates != null && prereqStates.Any(x => x == null || x != "" && x != "SATISFIED" && x != "NOT_SATISFIED")) prereqIds = null;
                    if (prereqIds != null && (prereqIds.Any(x => x == null || x == id) || prereqIds.Distinct().Count() != prereqIds.Length)) prereqIds = null;
                    var multi = Obj(Field(Obj(Field(Obj(Field(entry, "displayMetadata")), "shoppefront")), "multiPurchase"));
                    var maximum = Field(multi, "enabled") is bool && (bool)Field(multi, "enabled") ? Count(Field(multi, "maxQuantity")) : null;
                    var multiRaw = Field(Obj(Field(Obj(Field(entry, "displayMetadata")), "shoppefront")), "multiPurchase");
                    var multiKnown = (multiRaw == null || multi != null) && (Field(multi, "enabled") == null || Field(multi, "enabled") is bool &&
                        (!(bool)Field(multi, "enabled") || maximum > 0));
                    var shopMetadata = Obj(Field(Obj(Field(entry, "displayMetadata")), "shoppefront"));
                    var bundleType = Field(shopMetadata, "bundleType");
                    var bundleMembers = store == "MYTHIC_SHOP" && bundleType as string == "SKIN_WITH_BORDER_ICON" ? ParseSkinBundle(units) :
                        store == "JADE_SHOP" && (bundleType == null || bundleType as string == "SKIN_WITH_BORDER_ICON") ? ParseJadeBundle(units) : null;
                    var startRaw = Field(entry, "startTime");
                    DateTimeOffset start;
                    var hasStart = DateTimeOffset.TryParse(Text(startRaw), CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal, out start);
                    var delta = Field(fulfillment, "delta") == null ? 1L : Count(Field(fulfillment, "delta"));
                    var target = Field(fulfillment, "target") as string;
                    var grantCurrency = Id(Field(fulfillment, "currencyId"));
                    var grantLoot = target == "LOOT_LOOT_SERVER" ? Id(Field(Obj(Field(fulfillment, "payload")), "lootName")) : null;
                    var endRaw = Field(entry, "endTime");
                    DateTimeOffset end;
                    var hasEnd = DateTimeOffset.TryParse(Text(endRaw), CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal, out end);
                    recordOffers.Add(new LeagueStoreOffer
                    {
                        Store = store, StoreId = storeId, Id = id, Name = name, Category = category,
                        ItemType = itemType, ItemInstance = Id(Field(fulfillment, "itemId")) ?? Id(Field(fulfillment, "itemInstanceId")),
                        Prices = ParsePrices(Field(unit, "paymentOptions")),
                        Rules = ruleIds ?? (Field(entry, "purchaseLimits") == null ? Array.Empty<string>() : null),
                        End = hasEnd ? (DateTimeOffset?)end : null,
                        HasPrerequisites = prereqs != null && prereqs.Length > 0,
                        Start = hasStart ? (DateTimeOffset?)start : null, Delta = delta,
                        MaxOwned = Field(fulfillment, "maxQuantity") == null ? null : Count(Field(fulfillment, "maxQuantity")),
                        PrerequisiteIds = prereqIds, PrerequisiteStates = prereqStates,
                        GrantCurrencyId = grantCurrency, GrantLootName = grantLoot, BundleMembers = bundleMembers,
                        TagsKnown = tagsKnown, HasSku = skuIds.Contains(id), HasChaseTag = chaseIds.Contains(id),
                        PurchaseShapeKnown = units != null && (units.Length == 1 || bundleMembers != null) && prereqIds != null &&
                            (rules != null && ruleIds != null || Field(entry, "purchaseLimits") == null) && (startRaw == null || hasStart) && (endRaw == null || hasEnd) &&
                            (Field(fulfillment, "maxQuantity") == null || Count(Field(fulfillment, "maxQuantity")).HasValue) &&
                            (bundleType == null || bundleMembers != null) && multiKnown &&
                            Field(fulfillment, "dropTableId") == null && Field(fulfillment, "progressionCounterId") == null &&
                            target != "LOL_TRANSFER_SERVICE" && (Field(fulfillment, "target") == null || target != null) &&
                            (grantCurrency == null || target != "LOOT_LOOT_SERVER") && (Field(fulfillment, "currencyId") == null || grantCurrency != null) &&
                            (target != "LOOT_LOOT_SERVER" || grantLoot != null),
                        Complex = units == null || units.Length != 1 && bundleMembers == null || Field(entry, "prerequisites") != null && prereqs == null,
                        MaxQuantity = maximum > 1 ? (int?)maximum.Value : null
                    });
                }
                var byId = recordOffers.Skip(entries.Length).ToDictionary(x => x.Id, StringComparer.Ordinal);
                foreach (var offer in recordOffers)
                {
                    if (offer.PrerequisiteIds != null && offer.PrerequisiteIds.All(byId.ContainsKey))
                        offer.Prerequisites = offer.PrerequisiteIds.Select(id => byId[id]).ToArray();
                }
                result.AddRange(recordOffers.Take(entries.Length));
            }
            return result.ToArray();
        }

        internal static long? ParseWallet(byte[] bytes, string currency, bool strictUtf8 = false)
        {
            return Count(Field(Obj(Json(bytes, strictUtf8)), currency));
        }

        internal static HashSet<string> ParseOwned(byte[] bytes)
        {
            var rows = Rows(Json(bytes), 20000);
            if (rows == null) return null;
            var result = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                var ownership = Text(Field(row, "ownershipType"), 64);
                if (ownership == null) return null;
                if (ownership != "OWNED") continue;
                var uuid = Id(Field(row, "uuid"));
                if (uuid == null) return null;
                result.Add(uuid);
            }
            return result;
        }

        internal static HashSet<long> ParseOwnedContent(byte[] bytes, bool requireConsistentOwnership = false)
        {
            // Replacement characters in ownershipType could turn a corrupted owned row into a
            // claimed non-owned row and silently reduce the asset total.
            var rows = Rows(Json(bytes, strictUtf8: requireConsistentOwnership), 20000);
            if (rows == null) return null;
            var result = new HashSet<long>();
            var nonOwned = requireConsistentOwnership ? new HashSet<long>() : null;
            foreach (var row in rows)
            {
                var ownership = Text(Field(row, "ownershipType"), 64);
                if (ownership == null) return null;
                var owned = ownership == "OWNED";
                if (!owned && nonOwned == null) continue;
                var id = Count(Field(row, "itemId"));
                if (!id.HasValue || id.Value == 0) return null;
                if (owned)
                {
                    if (nonOwned?.Contains(id.Value) == true) return null;
                    result.Add(id.Value);
                }
                else
                {
                    if (result.Contains(id.Value)) return null;
                    nonOwned.Add(id.Value);
                }
            }
            return result;
        }

        internal static void ValidateOwnedAssetEncodingForSmokeTest()
        {
            var payload = Encoding.UTF8.GetBytes("[{\"itemId\":22,\"ownershipType\":\"OWNED\",\"name\":\"测试\"}]");
            var owned = ParseOwnedContent(payload, requireConsistentOwnership: true);
            var empty = ParseOwnedContent(Encoding.UTF8.GetBytes("[]"), requireConsistentOwnership: true);
            payload[Array.IndexOf(payload, (byte)'W')] = 0xff;
            if (owned == null || !owned.SetEquals(new long[] { 22 }) || empty?.Count != 0 ||
                ParseOwnedContent(payload, requireConsistentOwnership: true) != null)
                throw new InvalidOperationException("Corrupt encoding must leave the owned asset count unknown.");
        }

        internal static Dictionary<string, object> ParseVelocity(byte[] bytes) { return Obj(Json(bytes)); }

        internal static string CurrencyLabel(string currency)
        {
            switch (currency)
            {
                case "RP": return "点券";
                case "IP": case "BE": case "lol_blue_essence": return "蓝色精萃";
                case "lol_jade_ip": return "玉石商城代币";
                case "OE": return "橙色精萃";
                default: return currency;
            }
        }

        internal static bool IsJadeQuantityType(string type)
        {
            return type == "JADE_RUNE_MARK" || type == "JADE_RUNE_SEAL" || type == "JADE_RUNE_GLYPH" ||
                type == "JADE_RUNE_QUINTESSENCE" || type == "JADE_RUNE_PAGE";
        }

        internal static Dictionary<long, long> ParseQuantityInventory(byte[] bytes)
        {
            var rows = Rows(Json(bytes), 20000);
            if (rows == null) return null;
            var counts = new Dictionary<long, long>();
            foreach (var row in rows)
            {
                var id = Count(Field(row, "itemId"));
                var raw = Field(row, "quantity");
                var quantity = raw == null ? 1L : Count(raw);
                if (!id.HasValue || id.Value == 0 || !quantity.HasValue) return null;
                var previous = counts.TryGetValue(id.Value, out var existing) ? existing : 0;
                counts[id.Value] = previous + Math.Max(1L, quantity.Value);
            }
            return counts;
        }

        internal static long? QuantityOwned(string type, long id, Dictionary<long, long> counts)
        {
            if (counts == null || !IsJadeQuantityType(type) || id <= 0) return null;
            if (type == "JADE_RUNE_PAGE") return counts.Values.Sum() + 3;
            return counts.TryGetValue(id, out var n) ? n : 0;
        }

        internal static long QuantityCap(LeagueStoreOffer offer)
        {
            if (offer.MaxOwned > 0) return offer.MaxOwned.Value;
            return offer.ItemType == "JADE_RUNE_PAGE" ? 30 : offer.ItemType == "JADE_RUNE_QUINTESSENCE" ? 3 : 9;
        }

        private static bool QuantityOffer(LeagueStoreOffer offer)
        {
            return offer != null && offer.Store == "JADE_SHOP" && IsJadeQuantityType(offer.ItemType) &&
                offer.PurchaseShapeKnown && !offer.Complex && offer.TagsKnown && !offer.HasSku && !offer.HasChaseTag &&
                offer.GrantCurrencyId == null && offer.GrantLootName == null && offer.ItemInstance != null && offer.Prerequisites != null &&
                offer.Prerequisites.Length == 0 && offer.Rules != null && offer.Prices != null && offer.Prices.Length > 0 &&
                QuantityCap(offer) > 0;
        }

        private static bool BasicOffer(LeagueStoreOffer offer)
        {
            return offer != null && (offer.Store == "MYTHIC_SHOP" || offer.Store == "JADE_SHOP") &&
                offer.PurchaseShapeKnown && !offer.Complex && offer.TagsKnown && !offer.HasSku && !offer.HasChaseTag &&
                (offer.Store != "JADE_SHOP" || offer.BundleMembers == null) &&
                offer.GrantCurrencyId == null && offer.GrantLootName == null && offer.Delta == 1 && !offer.MaxQuantity.HasValue && !(offer.MaxOwned > 1) && offer.ItemInstance != null && offer.Rules != null &&
                offer.Prices != null && offer.Prices.Length > 0 && offer.PrerequisiteIds != null &&
                new[] { "SUMMONER_ICON", "EMOTE", "WARD_SKIN", "CHAMPION", "CHAMPION_SKIN",
                    "ACHIEVEMENT_TITLE", "NEXUS_FINISHER", "PORTRAIT", "REGALIA_BANNER" }.Contains(offer.ItemType);
        }

        internal static bool GrantOffer(LeagueStoreOffer offer)
        {
            return offer != null && offer.Store == "MYTHIC_SHOP" && offer.PurchaseShapeKnown && !offer.Complex &&
                offer.TagsKnown && !offer.HasSku && !offer.HasChaseTag && offer.ItemType == null && offer.ItemInstance == null &&
                (offer.GrantCurrencyId != null ^ offer.GrantLootName != null) && offer.Delta > 0 &&
                !(offer.MaxOwned > 0) && offer.Prerequisites != null && offer.Prerequisites.Length == 0 &&
                offer.Rules != null && offer.Prices != null && offer.Prices.Length > 0;
        }

        internal static bool TryResolveCurrency(byte[] bytes, string id, out string wallet, out string name)
        {
            wallet = name = null;
            var rows = Rows(Json(bytes), 4096);
            if (rows == null || id == null) return false;
            var matches = rows.Where(x => Id(Field(x, "capCurrencyId")) == id).ToArray();
            if (matches.Length != 1) return false;
            var key = Id(Field(matches[0], "lolCurrencyId"));
            wallet = key;
            name = Text(Field(matches[0], "title")) ?? Text(Field(matches[0], "name"));
            return key != null && name != null &&
                rows.Count(x => Id(Field(x, "lolCurrencyId")) == key) == 1;
        }

        internal static LeagueStorePurchasePlan[] BuildGrantPlans(LeagueStoreOffer offer, string name,
            string grantWallet, string grantLoot, string grantLootId, long? before, Dictionary<string, long?> wallets,
            Dictionary<string, object> velocity, DateTimeOffset now)
        {
            var none = Array.Empty<LeagueStorePurchasePlan>();
            if (!GrantOffer(offer) || !Active(offer, velocity, now) || name == null || !before.HasValue || before.Value < 0 || before.Value > int.MaxValue ||
                (offer.GrantCurrencyId != null ? grantWallet == null || grantLoot != null || grantLootId != null : grantLoot != offer.GrantLootName || grantWallet != null || !LeagueLobbyRoomService.SafeSegment(grantLootId)))
                return none;
            long allowance = offer.MaxQuantity ?? 1;
            foreach (var rule in offer.Rules)
            {
                var remaining = Count(Field(Obj(Field(velocity, rule)), "availableTokens"));
                if (!remaining.HasValue) return none;
                allowance = Math.Min(allowance, remaining.Value);
            }
            var plans = new List<LeagueStorePurchasePlan>();
            foreach (var price in offer.Prices)
            {
                if (price.Currency == grantWallet || !wallets.TryGetValue(price.Currency, out var balance) || !balance.HasValue) continue;
                var max = price.Cost == 0 ? allowance : Math.Min(allowance, balance.Value / price.Cost);
                // The API quantity is the fulfillment amount, not the number of packages.
                max = Math.Min(max, (int.MaxValue - before.Value) / offer.Delta.Value);
                if (max > MaxEntries - plans.Count) return none;
                for (int quantity = 1; quantity <= max; quantity++)
                {
                    var line = new LeagueStorePurchaseLine { Offer = offer, Price = price, Name = name, Balance = balance.Value,
                        Quantity = quantity, GrantWallet = grantWallet, GrantLoot = grantLoot, GrantLootId = grantLootId, GrantBefore = before };
                    plans.Add(new LeagueStorePurchasePlan { Offer = offer, Price = price, Name = name, Balance = balance.Value, Lines = new[] { line } });
                }
            }
            return plans.ToArray();
        }

        internal static bool JadeBundleOffer(LeagueStoreOffer offer)
        {
            return offer != null && offer.Store == "JADE_SHOP" && offer.BundleMembers != null &&
                offer.PurchaseShapeKnown && !offer.Complex && offer.TagsKnown && !offer.HasChaseTag &&
                offer.GrantCurrencyId == null && offer.GrantLootName == null && offer.Delta == 1 &&
                !offer.MaxQuantity.HasValue && !(offer.MaxOwned > 1) && offer.Rules != null &&
                offer.Prerequisites != null && offer.Prerequisites.Length == 0 &&
                offer.Prices != null && offer.Prices.Length > 0 &&
                offer.BundleMembers.All(x => x.BundlePrice != null && x.BundlePrice.Currency == "RP") &&
                SamePrice(offer.Prices[0], offer.BundleMembers[0].BundlePrice);
        }

        private static LeagueStorePurchasePlan[] BuildJadeBundlePlans(LeagueStoreOffer offer,
            Dictionary<string, LeagueStoreGameItem> game, Dictionary<string, long?> wallets,
            Dictionary<string, HashSet<string>> ownership, Dictionary<string, HashSet<long>> content,
            Dictionary<string, object> velocity, DateTimeOffset now)
        {
            var none = Array.Empty<LeagueStorePurchasePlan>();
            var members = offer.BundleMembers;
            if (!Active(offer, velocity, now) || members.Any(x => !game.TryGetValue(x.Instance, out var item) || item == null ||
                !ownership.TryGetValue(x.Type, out var ids) || ids == null) || BundleFullyOwned(offer, ownership)) return none;
            var held = members.Select(x => ownership[x.Type].Contains(x.Instance)).ToArray();
            for (int i = 0; i < members.Length; i++)
            {
                if (held[i] || members[i].Type != "CHAMPION_SKIN") continue;
                var skin = game[members[i].Instance];
                if (!(skin.Id > 0) || !content.TryGetValue("CHAMPION", out var champions) || champions == null ||
                    !content.TryGetValue("CHAMPION_SKIN", out var skins) || skins == null) return none;
                var champion = skin.Id.Value / 1000;
                var classic = champion >= 60000 ? champion - 60000 : champion;
                if (champion <= 0 || !champions.Contains(champion) && !champions.Contains(classic) &&
                    !members.Any(x => x.Type == "CHAMPION" && (game[x.Instance].Id == champion || game[x.Instance].Id == classic))) return none;
                if (skin.ParentSkin.HasValue && !skins.Contains(skin.ParentSkin.Value) &&
                    !members.Any(x => x.Type == "CHAMPION_SKIN" && game[x.Instance].Id == skin.ParentSkin.Value &&
                        !game[x.Instance].ParentSkin.HasValue)) return none;
            }
            if (!wallets.TryGetValue("RP", out var balance) || !balance.HasValue) return none;
            var line = new LeagueStorePurchaseLine { Offer = offer, Price = offer.Prices[0], Balance = balance.Value,
                Name = game[offer.ItemInstance].Name + " · 组合礼包", BundleOwned = held,
                BundleNames = members.Select(x => game[x.Instance].Name).ToArray() };
            if (line.TotalCost > balance.Value) return none;
            return new[] { new LeagueStorePurchasePlan { Offer = offer, Price = line.Price,
                Name = line.Name, Balance = line.Balance, Lines = new[] { line } } };
        }

        internal static bool CanPreview(LeagueStoreOffer offer)
        {
            return JadeBundleOffer(offer) || GrantOffer(offer) || QuantityOffer(offer) || BasicOffer(offer) && offer.Prerequisites != null && offer.Prerequisites.Length <= MaxPrerequisites &&
                offer.Prerequisites.All(x => BasicOffer(x) && x.BundleMembers == null && x.PrerequisiteIds.Length == 0 && x.StoreId == offer.StoreId) &&
                new[] { offer }.Concat(offer.Prerequisites).SelectMany(Entitlements).Select(x => x.Instance).Distinct().Count() ==
                    (offer.BundleMembers?.Length ?? 1) + offer.Prerequisites.Length;
        }

        internal static LeagueStoreGameItem ParseGameItem(byte[] bytes)
        {
            var row = Obj(Json(bytes));
            var name = Text(Field(row, "gipName"));
            if (name == null) return null;
            var raw = Field(row, "parentSkinId");
            var parent = Count(raw);
            if (raw != null && !parent.HasValue) return null;
            return new LeagueStoreGameItem { Name = name, Id = Count(Field(row, "id")), ParentSkin = parent > 0 ? parent : null };
        }

        private static bool Active(LeagueStoreOffer offer, Dictionary<string, object> velocity, DateTimeOffset now)
        {
            return (!offer.End.HasValue || offer.End > now) && (!offer.Start.HasValue || offer.Start <= now) &&
                offer.Rules.All(id => Count(Field(Obj(Field(velocity, id)), "availableTokens")) > 0);
        }

        internal static LeagueStorePurchasePlan[] BuildPlans(LeagueStoreOffer offer,
            Dictionary<string, LeagueStoreGameItem> game, Dictionary<string, long?> wallets,
            Dictionary<string, HashSet<string>> ownership, Dictionary<string, HashSet<long>> content,
            Dictionary<string, Dictionary<long, long>> quantityInventory,
            Dictionary<string, object> velocity, DateTimeOffset now)
        {
            var none = Array.Empty<LeagueStorePurchasePlan>();
            if (!CanPreview(offer)) return none;
            if (JadeBundleOffer(offer)) return BuildJadeBundlePlans(offer, game, wallets, ownership, content, velocity, now);
            if (QuantityOffer(offer))
            {
                if (!Active(offer, velocity, now) || !game.TryGetValue(offer.ItemInstance, out var item) ||
                    item == null || !(item.Id > 0) || !quantityInventory.TryGetValue(offer.ItemType, out var counts)) return none;
                var owned = QuantityOwned(offer.ItemType, item.Id.Value, counts);
                if (!owned.HasValue) return none;
                var cap = QuantityCap(offer);
                var allowance = Math.Max(0L, cap - owned.Value);
                foreach (var rule in offer.Rules)
                {
                    var remaining = Count(Field(Obj(Field(velocity, rule)), "availableTokens"));
                    if (!remaining.HasValue) return none;
                    allowance = Math.Min(allowance, remaining.Value);
                }
                if (allowance > MaxEntries / offer.Prices.Length) return none;
                var plans = new List<LeagueStorePurchasePlan>();
                foreach (var price in offer.Prices)
                {
                    if (!wallets.TryGetValue(price.Currency, out var balance) || !balance.HasValue) continue;
                    var max = price.Cost == 0 ? allowance : Math.Min(allowance, balance.Value / price.Cost);
                    for (int quantity = 1; quantity <= max; quantity++)
                    {
                        var line = new LeagueStorePurchaseLine { Offer = offer, Price = price, Name = item.Name,
                            Balance = balance.Value, Quantity = quantity, CountBefore = owned, OwnedContentId = item.Id, OwnedLimit = cap };
                        plans.Add(new LeagueStorePurchasePlan { Offer = offer, Price = price, Name = item.Name,
                            Balance = balance.Value, Lines = new[] { line } });
                    }
                }
                return plans.ToArray();
            }
            var all = new[] { offer }.Concat(offer.Prerequisites).ToArray();
            if (all.SelectMany(Entitlements).Any(x => !game.TryGetValue(x.Instance, out var item) || item == null ||
                !ownership.TryGetValue(x.Type, out var owned) || owned == null)) return none;
            if (BundleFullyOwned(offer, ownership)) return none;
            var needed = all.Where(x => !BundleFullyOwned(x, ownership)).ToArray();
            var bundleOwned = offer.BundleMembers?.Select(x => ownership[x.Type].Contains(x.Instance)).ToArray();
            var bundleNames = offer.BundleMembers?.Select(x => game[x.Instance].Name).ToArray();
            // The special client discount is only used for an owned primary skin, without missing prerequisites.
            if (bundleOwned != null && bundleOwned[0] && needed.Length != 1) return none;
            if (needed.Any(x => !Active(x, velocity, now))) return none;
            // The official request includes only explicitly linked, unowned prerequisites.
            // Numeric content ownership (not UUID ownership) determines champion and parent-skin eligibility.
            foreach (var skin in needed.Where(x => x.ItemType == "CHAMPION_SKIN" && !ownership[x.ItemType].Contains(x.ItemInstance)))
            {
                var item = game[skin.ItemInstance];
                if (!(item.Id > 0) || !content.TryGetValue("CHAMPION", out var champions) || champions == null) return none;
                var champion = item.Id.Value / 1000;
                var jadeBaseChampion = skin.Store == "JADE_SHOP" && champion >= 60000 ? champion - 60000 : champion;
                if (champion <= 0 || !champions.Contains(champion) && !champions.Contains(jadeBaseChampion) &&
                    !needed.Any(x => x.ItemType == "CHAMPION" && (game[x.ItemInstance].Id == champion ||
                        game[x.ItemInstance].Id == jadeBaseChampion))) return none;
                if (item.ParentSkin.HasValue)
                {
                    if (!content.TryGetValue("CHAMPION_SKIN", out var skins) || skins == null) return none;
                    if (!skins.Contains(item.ParentSkin.Value) && !needed.Any(x => x != skin && x.ItemType == "CHAMPION_SKIN" &&
                        game[x.ItemInstance].Id == item.ParentSkin.Value && !game[x.ItemInstance].ParentSkin.HasValue)) return none;
                }
            }
            // A shared limit cannot fund two required lines if fewer than two tokens remain.
            foreach (var rule in needed.SelectMany(x => x.Rules.Distinct()).GroupBy(x => x))
                if (!(Count(Field(Obj(Field(velocity, rule.Key)), "availableTokens")) >= rule.Count())) return none;
            var combinations = new List<LeagueStorePurchaseLine[]> { Array.Empty<LeagueStorePurchaseLine>() };
            foreach (var item in needed)
            {
                if (combinations.Count * item.Prices.Length > MaxQuotes) return none;
                combinations = combinations.SelectMany(lines => item.Prices
                    .Where(p => wallets.TryGetValue(p.Currency, out var balance) && balance.HasValue && balance.Value >= (item == offer && bundleOwned != null && bundleOwned[0] ? 0 : p.Cost))
                    .Select(p => lines.Concat(new[] { new LeagueStorePurchaseLine { Offer = item, Price = p,
                        Name = game[item.ItemInstance].Name + (item.BundleMembers == null ? "" : " · 皮肤图标礼包"), Balance = wallets[p.Currency].Value,
                        BundleOwned = item == offer ? bundleOwned : null, BundleNames = item == offer ? bundleNames : null } }).ToArray())).ToList();
                combinations = combinations.Where(lines => lines.GroupBy(x => x.Price.Currency)
                    .All(g => g.Sum(x => x.TotalCost) <= wallets[g.Key].Value)).ToList();
            }
            return combinations.Where(x => x.Length > 0).Select(lines => new LeagueStorePurchasePlan {
                Offer = offer, Price = lines[0].Price, Name = lines[0].Name, Balance = lines[0].Balance, Lines = lines }).ToArray();
        }

        internal static bool TryBuildRequest(LeagueStorePurchasePlan plan, out string body)
        {
            body = null;
            if (plan == null || !CanPreview(plan.Offer) || plan.Lines == null || plan.Lines.Length == 0 ||
                plan.Lines.Length > MaxPrerequisites + 1 || plan.Lines[0] == null || !ReferenceEquals(plan.Lines[0].Offer, plan.Offer) ||
                plan.Lines.Any(x => x == null || !(BasicOffer(x.Offer) || QuantityOffer(x.Offer) || GrantOffer(x.Offer) || JadeBundleOffer(x.Offer)) || x.Price == null ||
                    !x.Offer.Prices.Contains(x.Price) || x.Price.Cost < 0 || x.Quantity <= 0 || x.Name == null ||
                    (x.Offer.BundleMembers == null ? x.BundleOwned != null || x.BundleNames != null :
                        x.BundleOwned == null || x.BundleNames == null || x.BundleOwned.Length != x.Offer.BundleMembers.Length ||
                        x.BundleNames.Length != x.BundleOwned.Length || x.BundleOwned.All(y => y) || x.BundleNames.Any(string.IsNullOrEmpty) ||
                        x.BundleOwned[0] && plan.Lines.Length != 1 || JadeBundleOffer(x.Offer) &&
                        (plan.Lines.Length != 1 || !ReferenceEquals(x.Price, x.Offer.Prices[0]))) || x.Balance < x.TotalCost ||
                    (GrantOffer(x.Offer) ? !x.GrantBefore.HasValue || x.GrantBefore.Value < 0 || x.GrantAmount > int.MaxValue - x.GrantBefore.Value ||
                        x.Quantity > (x.Offer.MaxQuantity ?? 1) || x.CountBefore.HasValue ||
                        (x.Offer.GrantCurrencyId != null ? !LeagueLobbyRoomService.SafeSegment(x.GrantWallet) || x.GrantLoot != null || x.GrantLootId != null || x.GrantWallet == x.Price.Currency :
                            x.GrantLoot != x.Offer.GrantLootName || x.GrantWallet != null || !LeagueLobbyRoomService.SafeSegment(x.GrantLootId)) :
                    QuantityOffer(x.Offer) ? !x.CountBefore.HasValue || !(x.OwnedContentId > 0) || x.OwnedLimit != QuantityCap(x.Offer) ||
                        x.CountBefore.Value < 0 || x.CountBefore.Value + x.Quantity > x.OwnedLimit.Value : x.Quantity != 1 || x.CountBefore.HasValue) ||
                    !LeagueLobbyRoomService.SafeSegment(x.Price.Key) || !LeagueLobbyRoomService.SafeSegment(x.Offer.Id) ||
                    x.Offer.StoreId != plan.Offer.StoreId) ||
                plan.Lines.Skip(1).Any(x => !plan.Offer.Prerequisites.Contains(x.Offer)) ||
                plan.Lines.Select(x => x.Offer.Id).Distinct().Count() != plan.Lines.Length ||
                plan.Lines.GroupBy(x => x.Price.Currency).Any(g => g.Sum(x => x.TotalCost) > g.Min(x => x.Balance))) return false;
            body = new JavaScriptSerializer().Serialize(new
            {
                purchaseItems = plan.Lines.Select(x => new { catalogEntryId = x.Offer.Id, paymentOptions = new[] { x.Price.Key },
                    quantity = GrantOffer(x.Offer) ? x.GrantAmount : QuantityOffer(x.Offer) ? (long)x.Quantity : x.Offer.Delta.Value, storeId = x.Offer.StoreId }).ToArray(),
                purchaseTimeOut = 10000
            });
            return true;
        }

        internal static string ParseReceiptToken(byte[] bytes) { return Id(Json(bytes)); }
        internal static string ParseReceiptStatus(byte[] bytes)
        {
            var status = Text(Field(Obj(Json(bytes)), "status"), 64);
            return status == "Success" || status == "Failure" ? status : null;
        }

        internal static LeagueRewardDetail PurchaseRow(LeagueStorePurchasePlan plan)
        {
            return new LeagueRewardDetail { Name = plan.Name, Category = StoreTitle(plan.Offer.Store),
                Status = "可购买", Progress = plan.Lines[0].GrantBefore.HasValue ? plan.Lines[0].GrantAmount + " 单位" : plan.Lines.Sum(x => x.Quantity) + " 件", Reward = plan.Label + " · " +
                    string.Join(" / ", plan.Lines.Select(x => x.Name + " " + x.TotalCost + " " + CurrencyLabel(x.Price.Currency) +
                        (x.BundleOwned == null ? "" : "（" + string.Join(" / ", x.BundleNames.Select((n, i) => n + (x.BundleOwned[i] ? " 已拥有" : " 待领取") + (JadeBundleOffer(x.Offer) ? " " + (x.BundleOwned[i] ? 0L : x.Offer.BundleMembers[i].BundlePrice.Cost) + " 点券" : ""))) + "）") +
                        (x.GrantBefore.HasValue ? "（到账 " + x.GrantAmount + "，当前 " + x.GrantBefore.Value + "）" :
                        x.CountBefore.HasValue ? "（已拥有 " + x.CountBefore.Value + "/" + x.OwnedLimit.Value + "）" : ""))) +
                    "（余额 " + string.Join(" / ", plan.Lines.GroupBy(x => x.Price.Currency).Select(g => g.First().Balance + " " + CurrencyLabel(g.Key))) + "）",
                StoreOffer = plan.Offer, StorePlan = plan };
        }

        internal static LeagueRewardDetail ToRow(LeagueStoreOffer offer, Dictionary<string, long?> wallets,
            Dictionary<string, HashSet<string>> ownership, Dictionary<string, object> velocity, DateTimeOffset now)
        {
            var parts = new List<string>();
            if (offer.End.HasValue)
            {
                if (offer.End.Value <= now) parts.Add("已到期");
                else parts.Add("截止 " + offer.End.Value.ToLocalTime().ToString("MM-dd HH:mm", CultureInfo.InvariantCulture));
            }
            if (offer.GrantCurrencyId != null || offer.GrantLootName != null) parts.Add("每份 " + (offer.Delta?.ToString() ?? "未知") + " 单位");
            else if (offer.BundleMembers != null)
            {
                var known = offer.BundleMembers.All(x => ownership.TryGetValue(x.Type, out var ids) && ids != null);
                parts.Add(known ? "礼包已拥有 " + offer.BundleMembers.Count(x => ownership[x.Type].Contains(x.Instance)) + "/" + offer.BundleMembers.Length : "礼包拥有状态未知");
                if (JadeBundleOffer(offer)) parts.Add("点券组合礼包 · 不可退款");
                else if (known && ownership[offer.ItemType].Contains(offer.ItemInstance) && !BundleFullyOwned(offer, ownership)) parts.Add("已拥有皮肤，价格待核对");
            }
            else if (IsJadeQuantityType(offer.ItemType)) parts.Add("数量商品");
            else if (offer.ItemType != null && offer.ItemInstance != null)
            {
                if (ownership.TryGetValue(offer.ItemType, out var owned) && owned != null)
                    parts.Add(owned.Contains(offer.ItemInstance) ? "已拥有" : "未拥有");
                else parts.Add("拥有状态未知");
            }
            if (offer.HasPrerequisites) parts.Add("含前置商品");
            if (!offer.TagsKnown) parts.Add("支付类型待核对");
            else if (offer.HasSku) parts.Add(JadeBundleOffer(offer) ? "现金支付请使用大厅" : "需在大厅核对支付方式");
            if (offer.HasChaseTag) parts.Add("含特殊奖励选择");
            if (offer.Complex) parts.Add("组合商品");
            if (offer.Rules == null) parts.Add("限额未知");
            else if (offer.Rules.Length > 0)
            {
                var limits = offer.Rules.Select(id => Count(Field(Obj(Field(velocity, id)), "availableTokens"))).ToArray();
                parts.Add(limits.Any(x => !x.HasValue) ? "限额未知" : "剩余限额 " + limits.Min().Value);
            }
            if (offer.MaxQuantity.HasValue) parts.Add("单次上限 " + offer.MaxQuantity.Value);
            if (parts.Count == 0) parts.Add("已读取");
            var prices = JadeBundleOffer(offer) ?
                (offer.BundleMembers.All(x => ownership.TryGetValue(x.Type, out var ids) && ids != null) ?
                    offer.BundleMembers.Where(x => !ownership[x.Type].Contains(x.Instance)).Sum(x => x.BundlePrice.Cost) + " 点券" : "价格待核对") +
                    "（原价 " + offer.BundleMembers.Sum(x => x.BundlePrice.Cost) + " 点券）" :
                offer.Prices == null ? "价格待核对" : string.Join(" / ", offer.Prices.Select(p =>
            {
                var label = CurrencyLabel(p.Currency);
                return p.Cost + " " + label + (wallets.TryGetValue(p.Currency, out var balance) && balance.HasValue ?
                    "（余额 " + balance.Value + "）" : "（余额未知）");
            }));
            return new LeagueRewardDetail { Name = offer.Name,
                Category = StoreTitle(offer.Store) + (offer.Category == null ? "" : " · " + offer.Category),
                Status = string.Join(" · ", parts), Progress = "目录", Reward = prices, StoreOffer = offer };
        }
    }
}
