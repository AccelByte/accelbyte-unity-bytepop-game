// Copyright (c) 2024 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

using AppleAuth.Interfaces;

namespace AccelByte.ThirdParties.Apple
{
    public class AccelByteAppleErrorImpl : IAppleError
    {
        public int Code => code;
        public string Domain => domain;
        public string LocalizedDescription => localizedDescriptions;
        public string[] LocalizedRecoveryOptions => localizedRecoveryOptions;
        public string LocalizedRecoverySuggestion => localizedRecoverySuggestion;
        public string LocalizedFailureReason => localizedFailureReason;

        private int code;
        private string domain;
        private string localizedDescriptions;
        private string[] localizedRecoveryOptions;
        private string localizedRecoverySuggestion;
        private string localizedFailureReason;

        public AccelByteAppleErrorImpl(IAppleError error)
        {
            code = error.Code;
            domain = error.Domain;
            localizedDescriptions = error.LocalizedDescription;
            localizedRecoveryOptions = error.LocalizedRecoveryOptions;
            localizedRecoverySuggestion = error.LocalizedRecoverySuggestion;
            localizedFailureReason = error.LocalizedFailureReason;
        }
    }
}