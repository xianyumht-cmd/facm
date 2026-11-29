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

    internal sealed class LeagueStoreOffer
    {
        internal string Store, StoreId, Id, Name, Category, ItemType, ItemInstance;
        internal LeagueStorePrice[] Prices;
        internal string[] Rules;
        internal DateTimeOffset? End;
        internal bool HasPrerequisites, Complex, PurchaseShapeKnown;
        internal long? Delta;
        internal DateTimeOffset? Start;
        internal int? MaxQuantity;
    }

    internal sealed class LeagueStorePurchasePlan
    {
        internal LeagueStoreOffer Offer;
        internal LeagueStorePrice Price;
        internal string Name;
        internal long Balance;
        internal string Label { get { return Price.Cost + " " + LeagueStoreCatalogSource.CurrencyLabel(Price.Currency); } }
        internal bool SameQuote(LeagueStorePurchasePlan other)
        {
            return other != null && Offer.Store == other.Offer.Store && Offer.StoreId == other.Offer.StoreId &&
                Offer.Id == other.Offer.Id && Offer.ItemType == other.Offer.ItemType && Offer.ItemInstance == other.Offer.ItemInstance &&
                Offer.Delta == other.Offer.Delta && Offer.Start == other.Offer.Start && Offer.End == other.Offer.End &&
                Offer.Rules.SequenceEqual(other.Offer.Rules) && Price.Key == other.Price.Key && Price.Currency == other.Price.Currency &&
                Price.Cost == other.Price.Cost && Name == other.Name;
        }
    }

    // Shoppefront 16.23: active stores, first purchase unit, named wallets, ownership and velocity.
    // Catalog projection only: the server's purchase-specific validation remains authoritative.
    internal static class LeagueStoreCatalogSource
    {
        internal const string DigestPath = "/lol-shoppefront/v1/store-digests";
        internal const string VelocityPath = "/lol-shoppefront/v1/velocity";
        internal const string PurchasePath = "/lol-shoppefront/v1/bulk-purchases";
        internal const int MaxEntries = 5000, MaxCurrencies = 32;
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
            { "a093c683-eb2d-499c-a381-3ae50ddfe3c0", "REGALIA_BANNER" }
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

        private static object Json(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > MaxJson) return null;
            try { return new JavaScriptSerializer { MaxJsonLength = MaxJson }.DeserializeObject(Encoding.UTF8.GetString(bytes)); }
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

        internal static LeagueStoreOffer[] ParseCatalog(byte[] bytes, string store)
        {
            if (!Stores.Contains(store)) return null;
            var stores = Rows(Json(bytes), 128);
            if (stores == null) return null;
            var result = new List<LeagueStoreOffer>();
            var identities = new HashSet<string>(StringComparer.Ordinal);
            foreach (var record in stores)
            {
                var storeId = Id(Field(record, "id"));
                var entries = Rows(Field(record, "catalogEntries"), MaxEntries);
                if (storeId == null || entries == null || result.Count + entries.Length > MaxEntries) return null;
                var metadata = Obj(Field(Obj(Field(record, "displayMetadata")), "shoppefront"));
                var overrides = Obj(Field(metadata, "dataByCatalogEntry"));
                foreach (var entry in entries)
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
                    var prereqs = Field(entry, "prerequisites") as object[];
                    var multi = Obj(Field(Obj(Field(Obj(Field(entry, "displayMetadata")), "shoppefront")), "multiPurchase"));
                    var maximum = Field(multi, "enabled") is bool && (bool)Field(multi, "enabled") ? Count(Field(multi, "maxQuantity")) : null;
                    var shopMetadata = Obj(Field(Obj(Field(entry, "displayMetadata")), "shoppefront"));
                    var startRaw = Field(entry, "startTime");
                    DateTimeOffset start;
                    var hasStart = DateTimeOffset.TryParse(Text(startRaw), CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal, out start);
                    var delta = Field(fulfillment, "delta") == null ? 1L : Count(Field(fulfillment, "delta"));
                    DateTimeOffset end;
                    var hasEnd = DateTimeOffset.TryParse(Text(Field(entry, "endTime")), CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal, out end);
                    result.Add(new LeagueStoreOffer
                    {
                        Store = store, StoreId = storeId, Id = id, Name = name, Category = category,
                        ItemType = itemType, ItemInstance = Id(Field(fulfillment, "itemId")),
                        Prices = ParsePrices(Field(unit, "paymentOptions")),
                        Rules = ruleIds ?? (Field(entry, "purchaseLimits") == null ? Array.Empty<string>() : null),
                        End = hasEnd ? (DateTimeOffset?)end : null,
                        HasPrerequisites = prereqs != null && prereqs.Length > 0,
                        Start = hasStart ? (DateTimeOffset?)start : null, Delta = delta,
                        PurchaseShapeKnown = units != null && units.Length == 1 && prereqs != null && prereqs.Length == 0 &&
                            rules != null && ruleIds != null && (startRaw == null || hasStart) && hasEnd &&
                            Field(shopMetadata, "bundleType") == null && Field(fulfillment, "currencyId") == null &&
                            !new[] { "LOOT_LOOT_SERVER", "LOL_TRANSFER_SERVICE" }.Contains(Field(fulfillment, "target") as string),
                        Complex = units == null || units.Length != 1 || Field(entry, "prerequisites") != null && prereqs == null,
                        MaxQuantity = maximum > 1 ? (int?)maximum.Value : null
                    });
                }
            }
            return result.ToArray();
        }

        internal static long? ParseWallet(byte[] bytes, string currency) { return Count(Field(Obj(Json(bytes)), currency)); }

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

        internal static Dictionary<string, object> ParseVelocity(byte[] bytes) { return Obj(Json(bytes)); }

        internal static string CurrencyLabel(string currency)
        {
            switch (currency)
            {
                case "RP": return "点券";
                case "IP": case "BE": return "蓝色精萃";
                case "OE": return "橙色精萃";
                default: return currency;
            }
        }

        internal static bool CanPreview(LeagueStoreOffer offer)
        {
            // Ordinary single-entitlement Mythic offers; skins/chromas, bundles, BP gating and Jade-specific
            // quantity/ownership rules require their own validated plan rather than this simple path.
            return offer != null && offer.Store == "MYTHIC_SHOP" && offer.PurchaseShapeKnown && !offer.Complex &&
                !offer.HasPrerequisites && offer.Delta == 1 && !offer.MaxQuantity.HasValue &&
                offer.ItemInstance != null && offer.Rules != null && offer.Prices != null && offer.Prices.Length > 0 &&
                new[] { "SUMMONER_ICON", "EMOTE", "WARD_SKIN", "CHAMPION" }.Contains(offer.ItemType);
        }

        internal static string ParseGameName(byte[] bytes)
        { return Text(Field(Obj(Json(bytes)), "gipName")); }

        internal static LeagueStorePurchasePlan[] BuildPlans(LeagueStoreOffer offer, string name,
            Dictionary<string, long?> wallets, HashSet<string> owned, Dictionary<string, object> velocity, DateTimeOffset now)
        {
            if (!CanPreview(offer) || name == null || !offer.End.HasValue || offer.End <= now ||
                offer.Start.HasValue && offer.Start > now || owned == null || owned.Contains(offer.ItemInstance) ||
                offer.Rules.Any(id => !(Count(Field(Obj(Field(velocity, id)), "availableTokens")) > 0)))
                return Array.Empty<LeagueStorePurchasePlan>();
            return offer.Prices.Where(p => wallets.TryGetValue(p.Currency, out var balance) && balance.HasValue && balance.Value >= p.Cost)
                .Select(p => new LeagueStorePurchasePlan { Offer = offer, Price = p, Name = name, Balance = wallets[p.Currency].Value }).ToArray();
        }

        internal static bool TryBuildRequest(LeagueStorePurchasePlan plan, out string body)
        {
            body = null;
            if (plan == null || !CanPreview(plan.Offer) || plan.Price == null || !plan.Offer.Prices.Contains(plan.Price) ||
                plan.Price.Cost < 0 || plan.Balance < plan.Price.Cost || plan.Name == null ||
                !LeagueLobbyRoomService.SafeSegment(plan.Price.Key) || !LeagueLobbyRoomService.SafeSegment(plan.Offer.Id) ||
                !LeagueLobbyRoomService.SafeSegment(plan.Offer.StoreId)) return false;
            body = new JavaScriptSerializer().Serialize(new
            {
                purchaseItems = new[] { new { catalogEntryId = plan.Offer.Id, paymentOptions = new[] { plan.Price.Key },
                    quantity = plan.Offer.Delta.Value, storeId = plan.Offer.StoreId } },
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
                Status = "可购买", Progress = "1 件", Reward = plan.Label + "（余额 " + plan.Balance + "）",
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
            if (offer.ItemType != null && offer.ItemInstance != null)
            {
                if (ownership.TryGetValue(offer.ItemType, out var owned) && owned != null)
                    parts.Add(owned.Contains(offer.ItemInstance) ? "已拥有" : "未拥有");
                else parts.Add("拥有状态未知");
            }
            if (offer.HasPrerequisites) parts.Add("含前置商品");
            if (offer.Complex) parts.Add("组合商品");
            if (offer.Rules == null) parts.Add("限额未知");
            else if (offer.Rules.Length > 0)
            {
                var limits = offer.Rules.Select(id => Count(Field(Obj(Field(velocity, id)), "availableTokens"))).ToArray();
                parts.Add(limits.Any(x => !x.HasValue) ? "限额未知" : "剩余限额 " + limits.Min().Value);
            }
            if (offer.MaxQuantity.HasValue) parts.Add("单次上限 " + offer.MaxQuantity.Value);
            if (parts.Count == 0) parts.Add("已读取");
            var prices = offer.Prices == null ? "价格待核对" : string.Join(" / ", offer.Prices.Select(p =>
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
