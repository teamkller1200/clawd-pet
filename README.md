# clawd-pet

PC のリソース使用率に合わせて動く、Windows 用の常駐デスクトップペットです。

| リソース | 変化 |
|---|---|
| CPU | 屈伸の速さ（5% 未満で寝る） |
| メモリ | 横幅（0% で 0.5 倍、100% で 2 倍） |
| GPU | 体の色がオレンジから赤に変わり、80% 以上で湯気が出る |
| ディスク | 跳ねる高さ |

マウスを乗せると数値を表示します。左ドラッグで移動し、右クリックの「終了」で閉じます。

## ビルド

Windows 標準の .NET Framework の csc でビルドするので、追加のインストールは要りません。

```powershell
& C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ /codepage:65001 /out:clawd.exe pet.cs
```

## スタートアップ登録

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\register-startup.ps1
```

解除するときは、スタートアップフォルダの `clawd.lnk` を削除します。
