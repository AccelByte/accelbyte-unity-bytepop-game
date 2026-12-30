// Copyright (c) 2024 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

using AccelByte.Models;
using AppleAuth;
using AppleAuth.Interfaces;
using System.Threading;
using System.Threading.Tasks;

namespace AccelByte.ThirdParties.Apple
{
    public interface IGetAppleIdToken
    {
        Task<AccelByteResult<ICredential, AccelByteAppleError>> FetchAppleIdToken(IAppleAuthManager appleAuthManager, AppleAuthLoginArgs loginArgs, CancellationTokenSource cancellationTokenSource);
    }
}