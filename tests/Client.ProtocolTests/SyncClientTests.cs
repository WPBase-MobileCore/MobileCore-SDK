using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MegaApp.Sdk.Uwp;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

namespace MegaApp.Client.Core.Tests
{
    public sealed class SyncClientTests
    {
        private static readonly CancellationToken Ct = CancellationToken.None;
        private sealed class Memory : ISyncStateStore
        {
            public readonly Dictionary<string, string> Saved = new Dictionary<string, string>();
            public Task<string> LoadAsync(string key, CancellationToken ct) =>
                Task.FromResult(Saved.TryGetValue(key, out var json) ? json : null);
            public Task SaveAsync(string key, string json, CancellationToken ct)
            {
                Saved[key] = json;
                return Task.CompletedTask;
            }
        }

        private static SyncClient Client(Memory memory, Func<JObject, string> reply = null,
            string subject = "alice", string app = "reader", bool library = false) =>
            new SyncClient(subject, app, "phone", (method, path, body, ct) =>
            {
                Assert.Equal("POST", method);
                Assert.Equal("/api/v1/sync", path);
                return Task.FromResult(reply(JObject.Parse(body)));
            }, memory, new[] { "theme" }, library);

        private static SyncItem Item(Guid device, long version, string value, string kind = "setting", string key = "theme") =>
            new SyncItem { Kind = kind, Key = key, DeviceId = device, Version = version, Value = value, UpdatedAtUtc = DateTimeOffset.UtcNow };

        private static string Reply(long cursor, SyncItem[] items, object[] accepted = null, object[] conflicts = null, bool hasMore = false) =>
            JsonConvert.SerializeObject(new { cursor, items, hasMore, accepted = accepted ?? new object[0], conflicts = conflicts ?? new object[0] });

        [Fact]
        public async Task OfflineQueue_CoalescesByKeyAndIsolatesSubjectsAndApps()
        {
            var memory = new Memory();
            var client = Client(memory);
            await client.QueueAsync("setting", "theme", "Dark", Ct);
            await client.QueueAsync("setting", "theme", "Light", Ct);
            var first = await client.ReadAsync(Ct);
            Assert.Single(first.Pending);
            Assert.Equal("Light", first.Pending[0].Value);
            Assert.Equal(first.DeviceId, (await Client(memory).ReadAsync(Ct)).DeviceId);
            Assert.Empty((await Client(memory, subject: "bob").ReadAsync(Ct)).Pending);
            Assert.Empty((await Client(memory, app: "music").ReadAsync(Ct)).Pending);
            Assert.All(memory.Saved.Keys, k => Assert.Matches("^[0-9a-f]{64}$", k));
            await client.QueueAsync("setting", "theme", null, Ct);
            Assert.Null(Assert.Single((await client.ReadAsync(Ct)).Pending).Value);
        }

        [Fact]
        public async Task DroppedResponse_RetriesExactOperationBeforeSendingLaterEdit()
        {
            var memory = new Memory();
            Guid firstId = Guid.Empty;
            var calls = 0;
            var client = Client(memory, request =>
            {
                var operation = Assert.Single(request["changes"]);
                var mutationId = Guid.Parse((string)operation["mutationId"]);
                calls++;
                if (calls == 1)
                {
                    firstId = mutationId;
                    throw new TimeoutException();
                }
                if (calls == 2) Assert.Equal(firstId, mutationId);
                else Assert.NotEqual(firstId, mutationId);
                var value = calls == 2 ? "Dark" : "Light";
                Assert.Equal(value, (string)operation["value"]);
                Assert.Equal(calls == 2 ? 0L : 1L, (long)operation["baseVersion"]);
                var current = Item(Guid.Parse((string)request["deviceId"]), calls - 1, value);
                return Reply(calls - 1, new[] { current }, new[] { new { mutationId, current } });
            });
            await client.QueueAsync("setting", "theme", "Dark", Ct);
            await Assert.ThrowsAsync<TimeoutException>(() => client.SynchronizeAsync(Ct));
            await client.QueueAsync("setting", "theme", "Light", Ct);
            var result = await client.SynchronizeAsync(Ct);
            Assert.Equal(3, calls);
            Assert.Empty(result.Pending);
            Assert.Equal("Light", Assert.Single(result.Items).Value);
        }

        [Fact]
        public async Task AcknowledgedRetry_AfterAnotherDevicesUpdate_DoesNotOverwriteWithLaterEdit()
        {
            var memory = new Memory();
            var calls = 0;
            var other = Guid.NewGuid();
            var client = Client(memory, request =>
            {
                if (++calls == 1) throw new TimeoutException();
                var mutationId = (string)request["changes"][0]["mutationId"];
                var current = Item(other, 2, "System");
                return Reply(2, new[] { current }, new[] { new { mutationId, current } });
            });
            await client.QueueAsync("setting", "theme", "Dark", Ct);
            await Assert.ThrowsAsync<TimeoutException>(() => client.SynchronizeAsync(Ct));
            await client.QueueAsync("setting", "theme", "Light", Ct);
            var state = await client.SynchronizeAsync(Ct);
            Assert.Equal(2, calls);
            Assert.Empty(state.Pending);
            var conflict = Assert.Single(state.Conflicts);
            Assert.Equal("Light", conflict.Local.Value);
            Assert.Equal("System", conflict.Current.Value);
            await client.ResolveAsync(conflict.MutationId, true, Ct);
            Assert.Equal(2, Assert.Single((await client.ReadAsync(Ct)).Pending).BaseVersion);
        }

        [Theory]
        [InlineData("theme", "dark")]
        [InlineData("notifications.enabled", "1")]
        [InlineData("reading.font-size", "7")]
        [InlineData("reading.font-size", "97")]
        [InlineData("custom", "Bearer example")]
        public async Task InvalidPreference_CannotBlockQueue(string key, string value)
        {
            var memory = new Memory();
            var sync = new SyncClient("alice", "reader", "phone", (m, p, b, t) => Task.FromResult(""), memory, new[] { key });
            await Assert.ThrowsAsync<ArgumentException>(() => sync.QueueAsync("setting", key, value, Ct));
            Assert.Empty((await sync.ReadAsync(Ct)).Pending);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Conflict_IsExplicitAndRebasesOnLatestIncludingDeletion(bool keepLocal)
        {
            var memory = new Memory();
            var other = Guid.NewGuid();
            var client = Client(memory, request =>
            {
                var mutationId = (string)request["changes"][0]["mutationId"];
                var current = Item(other, 5, "Light");
                return Reply(6, new[] { Item(other, 6, null) }, conflicts: new[] { new { mutationId, current } });
            });
            await client.QueueAsync("setting", "theme", "Dark", Ct);
            var result = await client.SynchronizeAsync(Ct);
            Assert.Empty(result.Pending);
            var conflict = Assert.Single(result.Conflicts);
            Assert.Equal(6, conflict.Current.Version);
            Assert.Null(conflict.Current.Value);
            await client.ResolveAsync(conflict.MutationId, keepLocal, Ct);
            result = await client.ReadAsync(Ct);
            Assert.Empty(result.Conflicts);
            if (!keepLocal) Assert.Empty(result.Pending);
            else
            {
                var pending = Assert.Single(result.Pending);
                Assert.Equal(6L, pending.BaseVersion);
                Assert.NotEqual(conflict.MutationId, pending.MutationId);
            }
        }

        [Fact]
        public async Task Pagination_PreservesPerDeviceRecordsAndSharesFavorites()
        {
            var first = Guid.NewGuid();
            var second = Guid.NewGuid();
            var client = Client(new Memory(), request => (int)request["cursor"] == 0
                ? Reply(2, new[] { Item(first, 1, "1.0.0.0", "installed", "demo"), Item(first, 2, "true", "favorite", "demo") }, hasMore: true)
                : Reply(5, new[] { Item(second, 3, "2.0.0.0", "installed", "demo"), Item(second, 4, null, "favorite", "demo"),
                    Item(second, 5, "ignored", "setting", "private") }), library: true);
            var result = await client.SynchronizeAsync(Ct);
            Assert.Equal(5L, result.Cursor);
            Assert.Equal(3, result.Items.Count);
            Assert.Equal(2, result.Items.Count(i => i.Kind == "installed"));
            Assert.Null(result.Items.Single(i => i.Kind == "favorite").Value);
        }

        [Fact]
        public async Task MissingAcknowledgement_DoesNotDiscardQueueOrAdvanceCursor()
        {
            var client = Client(new Memory(), _ => Reply(10, new SyncItem[0]));
            await client.QueueAsync("setting", "theme", "Light", Ct);
            await Assert.ThrowsAsync<InvalidOperationException>(() => client.SynchronizeAsync(Ct));
            var current = await client.ReadAsync(Ct);
            Assert.Equal(0L, current.Cursor);
            Assert.Single(current.Pending);
        }

        [Fact]
        public async Task OptInRejectsUnlistedSensitiveOrInvalidChanges()
        {
            var memory = new Memory();
            var client = Client(memory);
            await Assert.ThrowsAsync<ArgumentException>(() => client.QueueAsync("setting", "other", "Light", Ct));
            await Assert.ThrowsAsync<ArgumentException>(() => client.QueueAsync("setting", "theme", "Bearer example", Ct));
            await Assert.ThrowsAsync<ArgumentException>(() => client.QueueAsync("favorite", "demo", "true", Ct));
            await Assert.ThrowsAsync<ArgumentException>(() => Client(memory, library: true).QueueAsync("update", "demo", "99999.0.0.0", Ct));
            Assert.Throws<ArgumentException>(() => new SyncClient("alice", "reader", "phone", (m, p, b, t) => Task.FromResult(""), memory, new[] { "refresh_token" }));
        }

        [Fact]
        public async Task BatchSplitsAtFifty_AndAckCannotRevertNewerPageData()
        {
            var memory = new Memory();
            var calls = 0;
            var other = Guid.NewGuid();
            var client = Client(memory, request =>
            {
                calls++;
                var batch = (JArray)request["changes"];
                Assert.Equal(calls == 1 ? 50 : 1, batch.Count);
                var device = Guid.Parse((string)request["deviceId"]);
                var accepted = batch.Select((p, i) => new
                {
                    mutationId = (string)p["mutationId"],
                    current = Item(device, (calls - 1) * 100 + i + 1, "true", "favorite", (string)p["key"])
                }).ToArray();
                return Reply(calls * 100, calls == 1 ? new[] { Item(other, 99, null, "favorite", "app0") } : new SyncItem[0], accepted);
            }, library: true);
            await client.QueueBatchAsync(Enumerable.Range(0, 51).Select(i =>
                new SyncChange { Kind = "favorite", Key = "app" + i, Value = "true" }), Ct);
            var final = await client.SynchronizeAsync(Ct);
            Assert.Equal(2, calls);
            Assert.Equal(51, final.Items.Count);
            Assert.Null(final.Items.Single(i => i.Key == "app0").Value);
        }
    }
}
