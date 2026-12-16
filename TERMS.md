# PhoeCord Local terms of use

Version: 2

Please read this before you install PhoeCord. It is short. You must accept it once; if it changes, you will be asked again.

## 1. What PhoeCord is

PhoeCord is an unofficial, open-source modification for the Discord client. It is **not affiliated with, endorsed by or supported by Discord Inc.** "Discord" is a trademark of its owner.

## 2. It breaks Discord's rules, and your account is at risk

Modifying the Discord client is against Discord's Terms of Service. Discord may limit, suspend or ban an account that uses a client modification. **You accept that risk.** Plugins that do many actions at once (mass delete, mass send, mass join and the like) make it higher. Nobody on the PhoeCord team can restore a banned account.

## 3. No warranty, no liability

PhoeCord is provided "as is". The developers are not liable for any loss or damage from using it. The exact wording is in sections 15 and 16 of the GPL-3.0-or-later in the [`LICENSE`](LICENSE) file.

## 4. What PhoeCord does on your computer

- It creates a **local certificate authority (CA)** that exists only on your computer. It can sign certificates only for `discord.com`, `discordapp.com`, `discord.gg` and their subdomains.
- It **adds that CA to your trust store**.
- It runs a **local proxy on `127.0.0.1`** that reads Discord API and Gateway traffic on this machine only. Other traffic is passed through untouched.
- Windows sign-in launch is opt-in. On other platforms setup can register startup services.
- Self-updates and remote plugin installation are disabled. Review and apply fixes manually.
- The loader runs code inside Discord. Plugins may contact third-party services.

To remove all of it, run `phoecord uninstall`. It undoes everything `phoecord setup` did.

## 5. Plugins from other people

Installing a third-party plugin is your choice and your responsibility. WASM plugins run in a sandbox and have only the rights they show. Native plugins run with full rights on your computer: install them only from sources you trust.

## 6. Local builds

This fork is distributed as source. The original project’s installers do not include these changes.

## 7. Reporting issues

Keep logs containing personal data, keys and session information private.


## 8. Changes

These terms can change. Every version has a number. When the number goes up, PhoeCord shows the terms again and you must accept them again.
