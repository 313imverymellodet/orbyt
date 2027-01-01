#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
#define MV_NATIVE_ADS
#endif
// A game whose Assets/csc.rsp defines MV_REVENUECAT (and that has the RevenueCat package) sells through RevenueCat.
#if MV_NATIVE_ADS && MV_REVENUECAT
#define MV_RC
#endif
using System;
using System.Linq;
using UnityEngine;
#if MV_NATIVE_ADS
using System.Collections.Generic;
using GoogleMobileAds.Api;
using GoogleMobileAds.Ump.Api;
using UnityEngine.Purchasing;
#endif

// Google Play / App Store monetization: AdMob rewarded ads (behind Google's consent form for EEA/UK players and,
// on iOS, Apple's tracking prompt) and a one-time "Remove Ads" purchase that works as an ad-free pass, so every
// reward is granted without a video. Only the phone builds use this; the browser build keeps its portal ads in WebBridge.
// Same file in every Mello Vibes game; only the per-game IDs below differ.
public static class Ads
{
    // ---- per-game settings (from AdMob → Apps). Google's test IDs until the real ones are pasted in;
    // AndroidBuild.Release and IosBuild refuse to ship them unless -testAds. ----
    public const string AndroidAppId = "ca-app-pub-3940256099942544~3347511713";
    public const string AndroidRewardedId = "ca-app-pub-3940256099942544/5224354917";
    public const string IosAppId = "ca-app-pub-3940256099942544~1458002511";
    public const string IosRewardedId = "ca-app-pub-3940256099942544/1712485313";
    public const string RemoveAdsProduct = "remove_ads";   // Play Console and App Store Connect: non-consumable
    public const string IosRemoveAdsProduct = "orbyt.remove_ads";   // App Store Connect product ID: unique across the whole developer account
    // RevenueCat public SDK keys (app.revenuecat.com → project → API keys: "appl_..." / "goog_..."). Only games built
    // with MV_REVENUECAT read them; an empty key keeps that platform on Unity IAP.
    public const string RevenueCatAppleKey = "";
    public const string RevenueCatGoogleKey = "";
    public const string RemoveAdsEntitlement = "no_ads";   // the RevenueCat entitlement remove_ads unlocks

    // Text in Apple's "Allow tracking?" prompt (Info.plist NSUserTrackingUsageDescription).
    public const string TrackingReason = "This lets us show you ads that are more relevant to you. You can say no and still play with every feature.";

    // The privacy policy, linked from inside every game (Apple guideline 5.1.1).
    public const string PrivacyPolicyUrl = "https://play.mellovibes.io/privacy";

    const string TestPublisher = "3940256099942544";
    public static bool AndroidUsesTestIds => AndroidAppId.Contains(TestPublisher) || AndroidRewardedId.Contains(TestPublisher);
    public static bool IosUsesTestIds => IosAppId.Contains(TestPublisher) || IosRewardedId.Contains(TestPublisher);
#if UNITY_IOS
    static string RewardedUnitId => IosRewardedId;
#else
    static string RewardedUnitId => AndroidRewardedId;
#endif

    public static bool Available { get; private set; }   // a rewarded video is loaded and can be shown now
    public static bool AdFree => PlayerPrefs.GetInt("ad_free", 0) == 1;
    public static bool CanBuyRemoveAds { get; private set; }   // the store is connected and the product is for sale
    public static string RemoveAdsPrice { get; private set; } = "";   // localized, e.g. "$2.99"
    public static bool PrivacyOptionsRequired { get; private set; }   // show a "Privacy" button (EEA/UK)
    public static bool Showing { get; private set; }   // a full-screen ad is up: don't treat the focus loss as a pause
    // Apple requires a visible "Restore Purchases" button for non-consumables; Google Play restores on its own.
    public static bool ShowRestoreButton => Application.platform == RuntimePlatform.IPhonePlayer && !AdFree;

    // Availability, price or ad-free state changed: refresh any buttons that depend on them.
    public static event Action Changed;

#if MV_NATIVE_ADS
    static bool started, adsStarted;
    static bool buying, restoring, restoreBusy, confirming;   // the player tapped NO ADS / RESTORE: ignore more taps, tell them how it went
    static float buyTapAt, restoreTapAt;   // a store that never answers only blocks the button for a minute
    const float StoreAnswerSecs = 60;
    static RewardedAd rewarded;
    static bool loading;
    static int retry;
    static StoreController store;
#endif
#if UNITY_IOS && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")] static extern int MV_TrackingStatus();
    [System.Runtime.InteropServices.DllImport("__Internal")] static extern void MV_RequestTracking(string receiver);

    // Receives the tracking prompt's answer from MelloNative.mm through UnitySendMessage.
    class TrackingReceiver : MonoBehaviour
    {
        public void OnTracking(string status) { StartAds(); Destroy(gameObject); }
    }
#endif

    // The store's product ID for Remove Ads: Apple needs one that no other app on the account uses, Google Play doesn't.
#if UNITY_IOS
    static string StoreProductId => IosRemoveAdsProduct;
#else
    static string StoreProductId => RemoveAdsProduct;
#endif

    // Call once at startup, after Mobile.Init().
    public static void Init()
    {
#if MV_NATIVE_ADS
        if (started) return;
        started = true;
        main = System.Threading.SynchronizationContext.Current;
#if MV_RC
        if (!string.IsNullOrEmpty(RevenueCatKey)) InitRevenueCat(); else
#endif
        InitStore();

        // Consent first: ads may only be requested once Google's UMP says so (it shows the form only where required).
        ConsentInformation.Update(new ConsentRequestParameters(), updateError => OnMain(() =>
        {
            if (updateError != null) Debug.LogWarning("Consent update failed: " + updateError.Message);
            ConsentForm.LoadAndShowConsentFormIfRequired(formError => OnMain(() =>
            {
                if (formError != null) Debug.LogWarning("Consent form failed: " + formError.Message);
                PrivacyOptionsRequired = ConsentInformation.PrivacyOptionsRequirementStatus == PrivacyOptionsRequirementStatus.Required;
                if (ConsentInformation.CanRequestAds()) AfterConsent();
                Changed?.Invoke();
            }));
        }));
        if (ConsentInformation.CanRequestAds()) AfterConsent();   // consent from an earlier session (always false before Update is called)
#endif
    }

    // Shows a rewarded video, then calls done(true) after it closes if the player earned the reward.
    // Ad-free players get done(true) straight away.
    public static void ShowRewarded(Action<bool> done)
    {
        if (AdFree) { done?.Invoke(true); return; }
#if MV_NATIVE_ADS
        if (rewarded == null || !rewarded.CanShowAd()) { Mobile.Event("video_unavailable"); done?.Invoke(false); Load(); return; }
        var ad = rewarded;
        rewarded = null;
        Available = false;
        bool earned = false, finished = false;
        void Finish()
        {
            if (finished) return;
            finished = true;
            Showing = false;
            AudioListener.pause = false;
            ad.Destroy();
            Load();
            Changed?.Invoke();
            done?.Invoke(earned);
        }
        ad.OnAdFullScreenContentClosed += Finish;
        ad.OnAdFullScreenContentFailed += e => { Debug.LogWarning("Rewarded ad failed to show: " + e.GetMessage()); Finish(); };
        Showing = true;
        AudioListener.pause = true;
        ad.Show(reward => earned = true);
#else
        done?.Invoke(false);
#endif
    }

    public static void BuyRemoveAds()
    {
#if MV_NATIVE_ADS
        if (AdFree || buying && Time.unscaledTime - buyTapAt < StoreAnswerSecs) return;   // a second tap while Apple's sheet is on its way would report a false failure
        Mobile.Event("noads_tap");
#if MV_RC
        if (rc != null) { BuyWithRevenueCat(); return; }
#endif
        var p = store?.GetProductById(StoreProductId);
        if (p == null) { StoreNotReady(); return; }
        buying = true; buyTapAt = Time.unscaledTime;
        store.PurchaseProduct(p);
#endif
    }

    // App Store: asks Apple for earlier purchases (may prompt for the Apple ID password). Every outcome shows an alert,
    // so the button never looks dead.
    public static void RestorePurchases()
    {
#if MV_NATIVE_ADS
        if (restoreBusy && Time.unscaledTime - restoreTapAt < StoreAnswerSecs) return;
#if MV_RC
        if (rc != null) { RestoreWithRevenueCat(); return; }
#endif
        if (store == null) { StoreNotReady(); return; }
        restoreBusy = true; restoreTapAt = Time.unscaledTime;
        store.RestoreTransactions((ok, error) =>
        {
            if (ok) restoring = true;
            else
            {
                restoreBusy = false;
                Mobile.Alert("Restore failed", string.IsNullOrEmpty(error) ? "The App Store didn't answer. Try again in a moment." : error);
            }
            store.FetchPurchases();
        });
#endif
    }

    public static void OpenPrivacyPolicy() => Application.OpenURL(PrivacyPolicyUrl);

    // Google's form for changing consent; required to be reachable when PrivacyOptionsRequired.
    public static void ShowPrivacyOptions()
    {
#if MV_NATIVE_ADS
        ConsentForm.ShowPrivacyOptionsForm(e => OnMain(() =>
        {
            if (e != null) Debug.LogWarning("Privacy options failed: " + e.Message);
            if (ConsentInformation.CanRequestAds()) StartAds();
        }));
#endif
    }

#if MV_NATIVE_ADS
    // Consent answers come before MobileAds.Initialize, and the plugin's own RaiseAdEventsOnUnityMainThread queue only
    // runs after it: with that flag on, the answer never arrives and no ad ever loads. So hop to Unity's thread ourselves.
    static System.Threading.SynchronizationContext main;
    static void OnMain(Action a) => main.Post(_ => a(), null);

    // iOS: Apple's tracking prompt comes after Google's consent form, then ads start either way
    // (a "no" just means non-personalized ads).
    static bool consented;
    static void AfterConsent()
    {
        if (consented) return;
        consented = true;
#if UNITY_IOS && !UNITY_EDITOR
        if (MV_TrackingStatus() == 0)
        {
            var go = new GameObject("MelloAdsTracking");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<TrackingReceiver>();
            MV_RequestTracking(go.name);
            return;
        }
#endif
        StartAds();
    }

    static void StartAds()
    {
        if (adsStarted) return;
        adsStarted = true;
        MobileAds.RaiseAdEventsOnUnityMainThread = true;   // only from here on, see OnMain
        MobileAds.Initialize(_ => Load());
    }

    static void Load()
    {
        if (!adsStarted || AdFree || loading || rewarded != null) return;
        loading = true;
        RewardedAd.Load(RewardedUnitId, new AdRequest(), async (ad, error) =>
        {
            loading = false;
            if (error != null || ad == null)
            {
                Debug.LogWarning("Rewarded ad failed to load: " + error?.GetMessage());
                retry = Math.Min(retry + 1, 6);
                await System.Threading.Tasks.Task.Delay(1000 * (1 << retry));   // 2s, 4s ... 64s
                Load();
                return;
            }
            retry = 0;
            rewarded = ad;
#if MV_RC
            ad.OnAdPaid += v => TrackAdRevenue(v, ad);
#endif
            Available = true;
            Changed?.Invoke();
        });
    }

    static async void InitStore()
    {
        try
        {
            store = UnityIAPServices.StoreController();
            store.OnProductsFetched += products =>
            {
                var p = products.FirstOrDefault(x => x.definition.id == StoreProductId);
                CanBuyRemoveAds = p != null && p.availableToPurchase;
                RemoveAdsPrice = p?.metadata.localizedPriceString ?? "";
                store.FetchPurchases();   // restores the pass after a reinstall or on a new phone
                Changed?.Invoke();
            };
            store.OnProductsFetchFailed += f =>
            {
                Debug.LogWarning("IAP products unavailable: " + f.FailureReason);
                RetryProducts();   // NO ADS stays hidden until the product arrives: a launch without network keeps asking
            };
            store.OnPurchasesFetched += orders =>
            {
                if (orders.ConfirmedOrders.Any(Owns)) Grant();
                foreach (var o in orders.PendingOrders) store.ConfirmPurchase(o);
                if (restoring) { restoring = restoreBusy = false; RestoreResult(); }
                if (confirming)
                {
                    confirming = false;
                    if (AdFree) Mobile.Alert("Ads removed", "Thank you! Every bonus is now yours without a video.");
                    else Mobile.Alert("Purchase failed", "The App Store didn't confirm it. Try RESTORE in a moment.");
                }
            };
            store.OnPurchasesFetchFailed += f =>
            {
                Debug.LogWarning("Purchases unavailable: " + f.FailureReason + " " + f.Message);
                if (confirming) Mobile.Alert("Purchase failed", "The App Store didn't confirm it. Try RESTORE in a moment.");
                else if (restoring) Mobile.Alert("Restore failed", "The App Store didn't answer. Try again in a moment.");
                confirming = restoring = restoreBusy = false;
            };
            store.OnPurchaseDeferred += order =>
            {
                buying = false;
                AwaitingApproval();
            };
            store.OnPurchasePending += order => { if (Owns(order)) Grant(); store.ConfirmPurchase(order); };
            store.OnPurchaseFailed += f =>
            {
                Debug.LogWarning("Purchase failed: " + f.FailureReason + " " + f.Details);
                buying = false;
                if (f.FailureReason == PurchaseFailureReason.DuplicateTransaction) { confirming = true; store.FetchPurchases(); return; }   // already paid: the fetch grants it
                if (f.FailureReason != PurchaseFailureReason.UserCancelled)
                    Mobile.Alert("Purchase failed", string.IsNullOrEmpty(f.Details) ? f.FailureReason.ToString() : f.Details);
            };
            await store.Connect();
            FetchStoreProducts();
        }
        catch (Exception e) { Debug.LogWarning("IAP unavailable: " + e.Message); }
    }

    static void FetchStoreProducts() =>
        store.FetchProducts(new List<ProductDefinition> { new ProductDefinition(StoreProductId, ProductType.NonConsumable) });

    static async void RetryProducts()
    {
        await System.Threading.Tasks.Task.Delay(30000);
        if (!AdFree && !CanBuyRemoveAds) FetchStoreProducts();
    }

    static bool Owns(Order o) => o.CartOrdered.Items().Any(i => i.Product.definition.id == StoreProductId);

    static void Grant()
    {
        if (buying) { buying = false; Mobile.Event("noads_purchased"); Mobile.Alert("Ads removed", "Thank you! Every bonus is now yours without a video."); }
        if (AdFree) return;
        PlayerPrefs.SetInt("ad_free", 1);
        PlayerPrefs.Save();
        rewarded?.Destroy(); rewarded = null; Available = false;
        Changed?.Invoke();
    }

    static void AwaitingApproval() =>
        Mobile.Alert("Waiting for approval", "Remove Ads will unlock as soon as this purchase is approved.");

    static void StoreNotReady() =>
        Mobile.Alert("Store not ready", "The App Store isn't connected yet. Check your internet connection and try again in a moment.");

    static void RestoreResult() => Mobile.Alert(AdFree ? "Purchases restored" : "Nothing to restore",
        AdFree ? "Ads are removed again. Thank you!" : "This Apple ID hasn't bought Remove Ads yet.");
#endif

#if MV_RC
    // ---------------- RevenueCat (MV_REVENUECAT games) ----------------
    // RevenueCat completes the App Store / Play purchase, keeps the receipt server-side and restores it on any device;
    // the remove_ads product unlocks the no_ads entitlement. AdMob's paid events go to RevenueCat's ad tracker so ad
    // and purchase revenue show up together.
    static Purchases rc;
    static bool rcReady;
    static string RevenueCatKey => Application.platform == RuntimePlatform.IPhonePlayer ? RevenueCatAppleKey : RevenueCatGoogleKey;

    class RevenueCatListener : Purchases.UpdatedCustomerInfoListener
    {
        public override void CustomerInfoReceived(Purchases.CustomerInfo info) => ApplyCustomerInfo(info);
    }

    // Purchases.Start sets up the native bridge; configure on the next frame, after it has run.
    class RevenueCatStarter : MonoBehaviour
    {
        System.Collections.IEnumerator Start()
        {
            yield return null;
            // Default picks StoreKit 2 where it exists, confirmed through the In-App Purchase key in RevenueCat. The
            // Builder alone would leave this on the enum's first value, StoreKit 1.
            rc.Configure(Purchases.PurchasesConfiguration.Builder.Init(RevenueCatKey).SetStoreKitVersion(Purchases.StoreKitVersion.Default).Build());
            rcReady = true;
            rc.GetCustomerInfo((info, error) => { if (error == null) ApplyCustomerInfo(info); });   // restores after a reinstall
            // NO ADS stays hidden until the product arrives, so a launch without network keeps asking: 5s, 10s ... 2 min
            for (float wait = 5; !CanBuyRemoveAds && !AdFree; wait = Mathf.Min(wait * 2, 120))
            {
                rc.GetProducts(new[] { StoreProductId }, (products, error) =>
                {
                    if (error != null) { Debug.LogWarning("RevenueCat products unavailable: " + error.Message); return; }
                    var p = products?.FirstOrDefault(x => x.Identifier == StoreProductId);
                    CanBuyRemoveAds = p != null;
                    RemoveAdsPrice = p?.PriceString ?? "";
                    Changed?.Invoke();
                }, "inapp");
                yield return new WaitForSecondsRealtime(wait);
            }
            Destroy(this);
        }
    }

    static void InitRevenueCat()
    {
        var go = new GameObject("RevenueCat");
        UnityEngine.Object.DontDestroyOnLoad(go);
        rc = go.AddComponent<Purchases>();
        rc.useRuntimeSetup = true;
        rc.listener = go.AddComponent<RevenueCatListener>();
        go.AddComponent<RevenueCatStarter>();
    }

    static void BuyWithRevenueCat()
    {
        if (!rcReady) { StoreNotReady(); return; }
        buying = true; buyTapAt = Time.unscaledTime;
        rc.PurchaseProduct(StoreProductId, result =>
        {
            if (result.Error != null)
            {
                buying = false;
                if (result.Error.ReadableErrorCode == "PAYMENT_PENDING_ERROR") AwaitingApproval();   // Ask to Buy: it unlocks when approved
                else if (!result.UserCancelled) StoreError("Purchase failed", result.Error);
                return;
            }
            // the store took the payment: the pass is the player's even if the entitlement isn't set up in RevenueCat
            Grant();
        }, "inapp");
    }

    static void RestoreWithRevenueCat()
    {
        if (!rcReady) { StoreNotReady(); return; }
        restoreBusy = true; restoreTapAt = Time.unscaledTime;
        rc.RestorePurchases((info, error) =>
        {
            restoreBusy = false;
            if (error != null) { StoreError("Restore failed", error); return; }
            ApplyCustomerInfo(info);
            RestoreResult();
        });
    }

    // RevenueCat's code (CONFIGURATION_ERROR, INVALID_CREDENTIALS, ...) points at what's missing in its dashboard.
    static void StoreError(string title, Purchases.Error e)
    {
        Debug.LogWarning(title + ": " + e);
        Mobile.Alert(title, e.Message + (string.IsNullOrEmpty(e.ReadableErrorCode) ? "" : " (" + e.ReadableErrorCode + ")"));
    }

    // The entitlement is the source of truth; owning the product also counts, in case the entitlement isn't set up yet.
    static void ApplyCustomerInfo(Purchases.CustomerInfo info)
    {
        if (info == null) return;
        bool owns = info.Entitlements?.Active != null && info.Entitlements.Active.ContainsKey(RemoveAdsEntitlement)
                    || info.AllPurchasedProductIdentifiers != null && info.AllPurchasedProductIdentifiers.Contains(StoreProductId);
        if (owns) Grant();
    }

    static void TrackAdRevenue(AdValue v, RewardedAd ad)
    {
        if (!rcReady) return;
        var precision = v.Precision == AdValue.PrecisionType.Precise ? RevenueCat.AdTracker.Precision.Exact
            : v.Precision == AdValue.PrecisionType.PublisherProvided ? RevenueCat.AdTracker.Precision.PublisherDefined
            : v.Precision == AdValue.PrecisionType.Estimated ? RevenueCat.AdTracker.Precision.Estimated
            : RevenueCat.AdTracker.Precision.Unknown;
        rc.AdTracker.TrackAdRevenue(new RevenueCat.AdRevenueData(RevenueCat.AdTracker.MediatorName.AdMob, RevenueCat.AdTracker.Format.Rewarded,
            RewardedUnitId, ad.GetResponseInfo()?.GetResponseId() ?? "", v.Value, v.CurrencyCode, precision));
    }
#endif
}
