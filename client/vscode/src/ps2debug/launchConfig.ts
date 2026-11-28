import * as fs from 'fs';
import * as path from 'path';
import * as vscode from 'vscode';

/** The settings section that holds how Ps2Emulator is launched. */
export const LAUNCH_SECTION = 'codedesigner.ps2Emulator';

/**
 * How Run launches Ps2Emulator: one field per `ps2` command-line option, read
 * from the `codedesigner.ps2Emulator.*` settings. Paths are as the user wrote
 * them (the caller resolves workspace-relative ones).
 */
export interface LaunchConfig {
    /** `ps2.exe`. */
    path: string;
    /** BIOS image: `ps2 bios <bios>`, or `--bios` with an ELF. */
    bios: string;
    /** Disc image (`--disc`). */
    disc: string;
    /** Run this ELF (`ps2 elf <elf>`) instead of booting the BIOS. */
    elf: string;
    /** Memory card (`--memcard`); empty: one kept in the extension's storage. */
    memcard: string;
    /** MechaCon NVRAM (`--nvram`); empty: the BIOS's .nvm beside it, else one in the extension's storage. */
    nvram: string;
    /** `--debug-server` address. */
    debugServer: string;
    /** `--network`. */
    network: boolean;
    /** `--window`. */
    window: boolean;
    /** `--renderer`; `default` leaves it to the emulator. */
    renderer: 'default' | 'gpu' | 'cpu';
    /** `--interpreter`. */
    interpreter: boolean;
    /** `--gs-inline`. */
    gsInline: boolean;
    /** `--mcp`. */
    mcp: boolean;
    /** `--readonly` (with `--mcp`). */
    mcpReadonly: boolean;
    /** `--steps`; 0 runs until stopped. */
    steps: number;
    /** `--trace`; 0 is off. */
    trace: number;
    /** Anything else, appended as given (e.g. `--press`, `--screenshot`). */
    extraArgs: string[];
}

/** The settings that hold files the panel can pick. */
export type LaunchPathSetting = 'path' | 'bios' | 'disc' | 'elf' | 'nvram';

/** The file settings' file-picker titles and filters. */
export const LAUNCH_PATH_SETTINGS: Record<LaunchPathSetting, { title: string; filters: { [name: string]: string[] } }> = {
    path:    { title: 'Select Ps2Emulator (ps2.exe)', filters: { 'Programs': ['exe'], 'All Files': ['*'] } },
    bios:    { title: 'Select PS2 BIOS', filters: { 'BIOS Images': ['bin', 'rom'], 'All Files': ['*'] } },
    disc:    { title: 'Select PS2 disc image', filters: { 'Disc Images': ['iso', 'bin', 'img'], 'All Files': ['*'] } },
    elf:     { title: 'Select a PS2 ELF', filters: { 'ELF': ['elf'], 'All Files': ['*'] } },
    nvram:   { title: 'Select the NVRAM (.nvm)', filters: { 'NVRAM': ['nvm'], 'All Files': ['*'] } },
};

/** Reads the launch settings. */
export function readLaunchConfig(): LaunchConfig {
    const c = vscode.workspace.getConfiguration(LAUNCH_SECTION);
    const text = (key: string) => (c.get<string>(key, '') ?? '').trim();
    const renderer = c.get<string>('renderer', 'default');
    return {
        path: text('path'),
        bios: text('bios'),
        disc: text('disc'),
        elf: text('elf'),
        memcard: text('memcard'),
        nvram: text('nvram'),
        debugServer: text('debugServer') || '127.0.0.1:28100',
        network: c.get<boolean>('network', false),
        window: c.get<boolean>('window', true),
        renderer: renderer === 'gpu' || renderer === 'cpu' ? renderer : 'default',
        interpreter: c.get<boolean>('interpreter', false),
        gsInline: c.get<boolean>('gsInline', false),
        mcp: c.get<boolean>('mcp', false),
        mcpReadonly: c.get<boolean>('mcpReadonly', false),
        steps: Math.max(0, Math.floor(c.get<number>('steps', 0) || 0)),
        trace: Math.max(0, Math.floor(c.get<number>('trace', 0) || 0)),
        extraArgs: (c.get<string[]>('extraArgs', []) ?? []).filter(a => typeof a === 'string' && a.length > 0),
    };
}

/**
 * The NVRAM that goes with a BIOS: the `.nvm` of the same name in its folder
 * (any case, as BIOS dumps come as `.NVM` or `.nvm`), or undefined.
 */
export function nvramBesideBios(bios: string): string | undefined {
    if (!bios) { return undefined; }
    const dir = path.dirname(bios);
    const stem = path.basename(bios, path.extname(bios)).toLowerCase();
    try {
        const name = fs.readdirSync(dir).find(f => f.toLowerCase() === `${stem}.nvm`);
        return name ? path.join(dir, name) : undefined;
    } catch {
        return undefined;
    }
}

/** Where the memory card and NVRAM go when the settings leave them empty. */
export interface StorageDefaults {
    memcard?: string;
    nvram?: string;
}

/**
 * The `ps2` arguments for a launch config (paths already resolved). Throws
 * when the config cannot run: no BIOS and no ELF.
 */
export function buildLaunchArgs(config: LaunchConfig, storage: StorageDefaults = {}): string[] {
    if (!config.elf && !config.bios) {
        throw new Error('Set a BIOS (codedesigner.ps2Emulator.bios) or an ELF (codedesigner.ps2Emulator.elf) first.');
    }
    const args = config.elf ? ['elf', config.elf] : ['bios', config.bios];
    if (config.elf && config.bios) { args.push('--bios', config.bios); }
    if (config.disc) { args.push('--disc', config.disc); }
    const memcard = config.memcard || storage.memcard;
    if (memcard) { args.push('--memcard', memcard); }
    const nvram = config.nvram || storage.nvram;
    if (nvram) { args.push('--nvram', nvram); }
    args.push(...launchOptionArgs(config));
    return args;
}

/** The `ps2` options that follow the files: the debug server, flags and extra arguments. */
export function launchOptionArgs(config: LaunchConfig): string[] {
    const args = ['--debug-server', config.debugServer];
    if (config.mcp) {
        args.push('--mcp');
        if (config.mcpReadonly) { args.push('--readonly'); }
    }
    if (config.window) { args.push('--window'); }
    if (config.network) { args.push('--network'); }
    if (config.renderer !== 'default') { args.push('--renderer', config.renderer); }
    if (config.interpreter) { args.push('--interpreter'); }
    if (config.gsInline) { args.push('--gs-inline'); }
    if (config.steps > 0) { args.push('--steps', String(config.steps)); }
    if (config.trace > 0) { args.push('--trace', String(config.trace)); }
    args.push(...config.extraArgs);
    return args;
}

/** Writes one launch setting for the user (all workspaces). */
export async function updateLaunchSetting(key: keyof LaunchConfig, value: unknown): Promise<void> {
    await vscode.workspace.getConfiguration(LAUNCH_SECTION).update(key, value, vscode.ConfigurationTarget.Global);
}

/** Opens the Settings editor on the launch settings. */
export function openLaunchSettings(): Thenable<unknown> {
    return vscode.commands.executeCommand('workbench.action.openSettings', LAUNCH_SECTION);
}

/**
 * Copies the old setup form's selections (emulator, BIOS, game) into the
 * settings, once: only into settings that are still unset everywhere.
 */
export async function migrateLegacySelections(legacy: { emulator?: string; bios?: string; game?: string }): Promise<boolean> {
    const c = vscode.workspace.getConfiguration(LAUNCH_SECTION);
    const unset = (key: string) => {
        const i = c.inspect<string>(key);
        return !i?.globalValue && !i?.workspaceValue && !i?.workspaceFolderValue;
    };
    // An old emulator selection may be PCSX2 or the retired built-in one: only Ps2Emulator carries over.
    const emulator = legacy.emulator && /(^|[\\/])ps2(\.exe)?$/i.test(legacy.emulator) ? legacy.emulator : undefined;
    let migrated = false;
    for (const [key, value] of [['path', emulator], ['bios', legacy.bios], ['disc', legacy.game]] as const) {
        if (value && unset(key)) {
            await c.update(key, value, vscode.ConfigurationTarget.Global);
            migrated = true;
        }
    }
    return migrated;
}
