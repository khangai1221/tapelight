# Tapelight

[![Build](../../actions/workflows/build.yml/badge.svg)](../../actions/workflows/build.yml)

Live market prices, price alerts and a US news countdown in one small Windows window. Free and open source.

**[Download](../../releases/latest)** | **[Join the Discord](https://discord.gg/jRH2HKgdD6)**

![Tapelight showing ten markets, trading hours and the next US release](docs/desk.png)

## Install

1. Download **Tapelight.exe** from the [latest release](../../releases/latest).
2. Move it to a folder where it can stay, then double-click it. A short tutorial shows you every button.

It runs on 64-bit Windows 10 and 11. There is no installer and no account.

**Windows may show "Windows protected your PC".** Tapelight is not code-signed yet, so Windows does not recognise its publisher. If you downloaded it from this page and want to run it, choose **More info**, then **Run anyway**. You can also [build it yourself](#build-it-yourself) from the source. Each release lists the file's SHA-256 so you can check your download.

**To remove it:** open Settings, choose **Delete my data**, then delete Tapelight.exe.

## What it does

- **Live prices** for crypto, major currency pairs, gold and US stock tokens. Search the rest of Kraken's markets with "Add market".
- **Alerts:** open a market and click the chart at a price, or type one. Alerts work while Tapelight is running, including from the tray.
- **US news countdown:** jobs, inflation, Fed decisions, GDP and more, with a warning 10 minutes before big releases.
- **Light strip:** one light per market. Green is up over 24 hours, red is down, brighter is a bigger move.
- **Trading hours** for Tokyo, London and New York in your own time.
- **Open in** TradingView, MetaTrader 5, Binance, Kraken Pro or Yahoo Finance.
- **Small view** that shrinks to a strip.

![An open market with its chart and a price alert](docs/alert.png)

## Good to know

- Prices come from Kraken and can differ from your broker's. Gold is the PAXG token, which tracks one ounce. Stocks are Kraken's stock tokens, not shares.
- AUD/CAD and seven other pairs are calculated from two dollar pairs.
- "Thinly traded, may be off" means few people trade that pair on Kraken.
- The calendar comes from the Federal Reserve, Bureau of Economic Analysis and Census Bureau. Labor Department dates and 2027 Fed meetings are built in, and can change without Tapelight knowing.
- Information only, not financial advice. Tapelight cannot place trades.
- Not affiliated with Kraken, TradingView or any other company named here.

## Privacy

No account, ads, cookies or tracking. Your settings stay on your PC in `%APPDATA%\Tapelight`. Read the [privacy notice](legal/privacy.md) and [terms](legal/terms.md).

## Build it yourself

You need nothing but Windows. The build uses the C# compiler that comes with it:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

The app appears in `dist`. `test.ps1` and `test-tour.ps1` drive the real app like a user, with separate settings from your own.

GitHub also builds every change automatically. See the [builds](../../actions).

## Code signing policy

Tapelight is **not signed yet**. We plan to apply to the SignPath Foundation, which signs open-source projects for free. If they accept, signed releases will say: "Free code signing provided by [SignPath.io](https://signpath.io), certificate by [SignPath Foundation](https://signpath.org)".

- Only files built by GitHub from this repository will be signed.
- Committer and reviewer: [khangai1221](https://github.com/khangai1221), who reviews every outside change.
- Approver: [khangai1221](https://github.com/khangai1221), who approves each release by hand.
- Privacy: read the [privacy notice](legal/privacy.md). Tapelight asks [Kraken](https://www.kraken.com/legal/privacy), the [Federal Reserve](https://www.federalreserve.gov/privacy.htm), the [Bureau of Economic Analysis](https://www.bea.gov/privacy) and the [Census Bureau](https://www.census.gov/about/policies/privacy.html) for public data. Their own policies apply.

## Help out

Bug reports and ideas are welcome in [Issues](../../issues). Say which version of Windows you use and what you expected to happen.

You can also [join the Discord](https://discord.gg/jRH2HKgdD6) to get help, suggest features or show what you are building.

Contact: khangaijagaa@gmail.com

## License

[MIT](LICENSE)
