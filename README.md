# 駐車練習ソフト

PCの3D画面を見ながら、iPhoneを傾けてハンドルを操作し、駐車を練習するソフトです。

現在は最初の段階の「接続の試作」です。iPhoneを傾けると、PC画面のハンドルが回ります。車や駐車場はまだありません。

## 資料

- [要件定義書](docs/要件定義書.md)
- [実機確認の手順](docs/実機確認の手順.md)
- [テスト報告](docs/テスト報告.md)

## 構成

| フォルダー | 内容 |
| --- | --- |
| `src/ParkingPractice.Core` | 傾きの変換、接続の状態、遅れの測定。通信や画面に依存しない |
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

## 証明書の扱い

iPhoneのブラウザで傾きを読み取るには、暗号化通信が必要です。このソフトは初回の起動時に専用の証明書を作り、PCの `%APPDATA%\Godot\app_userdata\駐車練習ソフト\certificates` に保存します。

- 証明書が有効な相手は、家庭内のIPv4アドレスだけに制限しています。
- このフォルダーのファイルには秘密鍵が入っています。人に渡したり、GitHubに登録したりしないでください。
