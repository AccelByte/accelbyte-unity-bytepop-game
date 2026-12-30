using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using UnityEngine;

namespace BytePop.AGS.Access.Authentication
{
    /// <summary>
    /// Gets a Google or Apple identity token from the native bridge registered for this platform.
    /// It never changes the AGS session: the caller logs in or links with the token.
    /// </summary>
    /// <remarks>
    /// The bridges live in platform-only assemblies (Google/Native, Apple/Native) that this assembly cannot
    /// reference, so they register themselves here at startup.
    /// </remarks>
    public sealed class ProviderAuth
    {
        private static readonly Dictionary<LoginMethod, Action<Action<ProviderCredential>>> Bridges =
            new Dictionary<LoginMethod, Action<Action<ProviderCredential>>>();

        public static void Register(LoginMethod method, Action<Action<ProviderCredential>> request) => Bridges[method] = request;
        public static void Unregister(LoginMethod method) => Bridges.Remove(method);

        private readonly LoginMethod method;
        private readonly ConcurrentQueue<Action> completions = new ConcurrentQueue<Action>();
        private bool pending, cancelled;

        public ProviderAuth(LoginMethod method) => this.method = method;

        public bool Available => Bridges.ContainsKey(method);

        public void Request(Action<ProviderCredential> completed)
        {
            if (pending)
                return;
            if (!Bridges.TryGetValue(method, out var bridge))
            {
                completed(new ProviderCredential(AccountActionResult.Fail("This sign-in method is unavailable or not configured on this platform.")));
                return;
            }

            pending = true;
            cancelled = false;
            bool settled = false;
            // Native results can arrive on another thread and more than once; queue them for the main thread.
            void Finish(ProviderCredential result) => completions.Enqueue(() =>
            {
                if (settled)
                    return;
                settled = true;
                pending = false;
                completed(cancelled ? new ProviderCredential(AccountActionResult.Cancel()) : result);
            });

            try { bridge(Finish); }
            catch (Exception e)
            {
                // Log the type and message only, never credentials, so native setup problems are diagnosable.
                Debug.LogWarning($"[{method} sign-in] Could not start: {e.GetType().Name}: {e.Message}");
                Finish(new ProviderCredential(AccountActionResult.Fail("The provider could not open sign-in. Please try again.")));
            }
        }

        public void CancelPending()
        {
            if (pending)
                cancelled = true;
        }

        /// <summary>Delivers finished requests. Call this every frame from the main thread.</summary>
        public void DeliverCompletions()
        {
            while (completions.TryDequeue(out var completion))
                completion();
        }
    }
}
