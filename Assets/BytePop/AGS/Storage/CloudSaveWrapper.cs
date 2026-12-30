using System;
using AccelByte.Core;

namespace BytePop.AGS.Storage
{
    /// <summary>Stores the player's progress and audio preferences in separate private records.</summary>
    public sealed class CloudSaveWrapper : ISettingsStore
    {
        private static string Key => BytePopDeployment.Current.cloudSave;
        private readonly ApiClient api;

        public CloudSaveWrapper(ApiClient api) => this.api = api;

        /// <summary>
        /// Calls back with (read succeeded, progress). A successful read with null progress means AGS confirmed
        /// that there is no record yet.
        /// </summary>
        public void Read(Action<bool, CloudProgress> done) => api.GetCloudSave().GetUserRecord(Key, result =>
        {
            if (result.IsError)
            {
                done(result.Error.Code == ErrorCode.PlayerRecordNotFound, null);
                return;
            }
            var progress = CloudProgress.FromFields(result.Value?.value);
            done(progress != null, progress);
        });

        public void ReadSettings(Action<bool, BytePopSettings?> done) =>
            api.GetCloudSave().GetUserRecord(BytePopDeployment.Current.settingsRecord, result =>
            {
                if (result.IsError)
                {
                    done(result.Error.Code == ErrorCode.PlayerRecordNotFound, null);
                    return;
                }
                var value = BytePopSettings.FromFields(result.Value?.value);
                done(value.HasValue, value);
            });

        public void WriteSettings(BytePopSettings settings, Action<bool> done) =>
            api.GetCloudSave().ReplaceUserRecord(BytePopDeployment.Current.settingsRecord,
                settings.ToFields(), result => done(!result.IsError));

        // ReplaceUserRecordCheckLatest would make the record public, so callers compare Revision before writing.
        public void Write(BytePopState state, int revision, Action<bool> done) => api.GetCloudSave().ReplaceUserRecord(
            Key, CloudProgress.ToFields(state, revision), result => done(!result.IsError));
    }
}
