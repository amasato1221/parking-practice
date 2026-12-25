# 駐車練習ソフト

PCの3D画面を見ながら、iPhoneを傾けてハンドルを操作し、駐車を練習するソフトです。

要件定義書の4つの段階をすべて実装しました。

- バック駐車、前向き駐車、縦列駐車を、3段階の難しさと2つの車種で練習できます。
- 手順の案内を見ながら枠に入れると、100点満点で採点され、走行を真上から振り返れます。
- 2台以上のモニターがあれば、左、前、右の景色を並べます。割り当ては「接続と設定」の「モニター」で変えられます。
- iPhoneは、傾ける代わりに、画面のハンドルを指で回して操作することもできます。

iPhoneがなくても、キーボードで同じ操作ができます。キーの割り当ては、画面の「接続と設定」に出ます。

## 資料

- [要件定義書](docs/要件定義書.md)
- [実機確認の手順](docs/実機確認の手順.md)
- [テスト報告](docs/テスト報告.md)

## 構成

| フォルダー | 内容 |
| --- | --- |
| `src/ParkingPractice.Core` | 車の動き、駐車場、接触と終了の判定、手順の案内、採点、記録、振り返り、設定、モニターの割り当て、傾きの変換、接続の状態。通信や画面に依存しない。車の寸法は `Vehicles` のファイルで決める |
| `src/ParkingPractice.Connection` | 証明書の作成、HTTPSとWebSocketの通信、iPhoneの操作画面(`wwwroot`) |
| `app` | PCの画面(Godot) |
| `tests` | .NETのテストと、操作画面のブラウザテスト |

## 開発環境

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Godot 4.8 の .NET版](https://godotengine.org/download)
- Node.js 22以降(操作画面のテストだけに使用)

```sh
# .NETのテスト
dotnet test tests/ParkingPractice.Tests

# 操作画面のテスト
cd tests/web
npm ci
npx playwright install chromium
npm test
```

ソフトを動かすには、Godotで `app/project.godot` を開いて実行します。

## 記録と設定の扱い

練習の結果は `%APPDATA%\Godot\app_userdata\駐車練習ソフト\records.json` に保存します。外部へは送りません。このファイルを削除すると、記録が消えます。

モニターの割り当てや音量などの設定は、同じフォルダーの `settings.json` に保存します。削除すると標準に戻ります。

## 証明書の扱い

iPhoneのブラウザで傾きを読み取るには、暗号化通信が必要です。このソフトは初回の起動時に専用の証明書を作り、PCの `%APPDATA%\Godot\app_userdata\駐車練習ソフト\certificates` に保存します。

- 証明書が有効な相手は、家庭内のIPv4アドレスだけに制限しています。
- このフォルダーのファイルには秘密鍵が入っています。人に渡したり、GitHubに登録したりしないでください。
