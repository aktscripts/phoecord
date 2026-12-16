//! Proxy shutdown helpers.
use crate::tf;
use anyhow::Result;
use phoecord_i18n::Localizer;
use phoecord_installer::system::{Env, RealSystem};

fn stop_all() -> Result<Vec<u32>> {
    let env = Env::system()?;
    phoecord_installer::uninstall::stop_proxies(&env, &RealSystem)
}

/// `phoecord stop`: stop the running proxies of this install (the Windows setup runs it before it
/// replaces files).
pub fn stop(l10n: &Localizer) -> Result<()> {
    let pids = stop_all()?;
    if pids.is_empty() {
        println!("{}", l10n.t("cli-stop-none"));
    }
    for pid in pids {
        println!(
            "{}",
            tf(l10n, "cli-uninstall-stopped", &[("pid", &pid.to_string())])
        );
    }
    Ok(())
}
