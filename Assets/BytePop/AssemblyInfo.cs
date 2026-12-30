using System.Runtime.CompilerServices;

// The EditMode tests use the internal purchase seams (the NativeGooglePurchase constructor, IGooglePlayStore,
// SyncGoogleOrder) and the purchase timings, without making them public.
[assembly: InternalsVisibleTo("BytePop.Tests")]
