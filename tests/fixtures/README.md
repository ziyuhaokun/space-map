# Shared scan spec

`scan-spec.json` 是扫描器的跨语言行为契约。

- 消费方：`space-map` 的 `tests/Space.Map.Core.Tests/ScanSpecFixtureTests.cs`
- 消费方：`space-map-rust` 的 `crates/space-map-core/tests/spec_fixture.rs`
- 规则：两个仓库里的这份文件必须逐字节一致；改规格时两边同时改。
- 本地交叉校验：把 `SPACE_MAP_FIXTURE` 指向同一个文件，再分别跑两边的测试。
