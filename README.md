# RelicChoiceStandalonePatch

Slay the Spire 2 用の非公式パッチ MOD です。RelicRewardChoice と STS2 Mod Manager の作者とは無関係です。

RelicRewardChoice(確認済みの版)は、STS2 Mod Manager(STS2MM)を依存 MOD として宣言していますが、STS2MM がなくても動作します。STS2MM を入れていないと、ゲームが依存の不足を理由に RelicRewardChoice を読み込みません。このパッチは、**確認済みの版に限り**、その 1 件の依存宣言を読み込みの直前にメモリ上で外します。

- ディスク上のファイルは何も書き換えません。RelicRewardChoice のコード・DLL・アセットは含まず、改変もしません。
- STS2MM が導入されている場合は何もしません(ゲームの通常の動作のままです)。
- STS2MM を使用している場合、このパッチは不要です。本物の STS2MM との同時導入は未検証です(STS2MM と同じ ID の空 MOD がある場合に何もしないことは確認しています)。
- 確認していない版、または DLL が確認済みのものと異なる場合は、何もしません。その旨がログに残ります。
- ほかの MOD には触れません。

## 対象

| 対象 MOD | 確認済みの版 |
|---|---|
| RelicRewardChoice | 1.8.3(DLL の SHA-256 が `48a0b590…b36d2` のもの) |

確認済みの版とその根拠は `compat.json` に記録しています。版が上がると許可リストにない版として扱い、何もしません。

## STS2MM がないときの違い

RelicRewardChoice の設定画面は、STS2MM がない場合は ModConfig に登録されます。ModConfig も入れていない場合は、RelicRewardChoice の既定値で動作します。

## 導入と削除

1. [Releases](https://github.com/STS2-Modding/RelicChoiceStandalonePatch/releases) から ZIP を取得します。
2. ZIP の中の `RelicChoiceStandalonePatch` フォルダーを、ゲームの `mods` フォルダーへ置きます。
3. RelicRewardChoice を有効にしてゲームを起動します。ログに `[RelicChoiceStandalonePatch] active` が出ます。

削除は、このフォルダーを消すだけです。ほかに残るものはありません。

読み込み順で RelicRewardChoice がこのパッチより前になった場合は、パッチが読み込み後に RelicRewardChoice(と、それが原因で読み込めなかった MOD)を読み込み直します。

マルチプレイでは、全員が RelicRewardChoice を読み込める状態である必要があります。このパッチ自体はゲームプレイを変えず、MOD 一覧の照合には現れません。マルチ中の同期の修正は含みません(別のパッチ [RelicChoiceSyncFix](https://github.com/STS2-Modding/RelicChoiceSyncFix) が担当します。併用できます)。

## テスト

前提: .NET 9 SDK、ゲームが導入済みであること。ゲームのフォルダーは環境変数 `STS2_PATH` で指します。

```
pwsh tools/test.ps1
```

依存の判定、STS2MM がある場合・未確認の版の場合に何もしないこと、失敗してもゲームを止めないこと、導入済みのゲームに対するフックの存在確認を行います。何も導入・変更しません。実ゲームでの結合テストは、このリポジトリには含みません。

## ビルド

```
pwsh tools/package.ps1
```

`dist/RelicChoiceStandalonePatch-<版>.zip` と `dist/SHA256SUMS` ができます。環境変数 `STS2_PATH`(または `-p:Sts2Path=...`)でゲームのフォルダーを指します。

## ライセンス

MIT License(`LICENSE`)。Copyright (c) 2026 LoserCorgi。RelicRewardChoice と STS2MM のコードは含みません。
