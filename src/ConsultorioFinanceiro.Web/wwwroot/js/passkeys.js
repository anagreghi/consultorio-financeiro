// Ponte entre o Blazor e a API WebAuthn do navegador (navigator.credentials).
// O servidor manda as opções em JSON com base64url; o navegador quer ArrayBuffer. A resposta faz o caminho inverso.

const paraBytes = (b64url) => {
    const b64 = b64url.replace(/-/g, "+").replace(/_/g, "/").padEnd(Math.ceil(b64url.length / 4) * 4, "=");
    return Uint8Array.from(atob(b64), (c) => c.charCodeAt(0)).buffer;
};

const paraTexto = (buffer) => {
    if (!buffer) return null;
    let binario = "";
    for (const byte of new Uint8Array(buffer)) binario += String.fromCharCode(byte);
    return btoa(binario).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
};

// só o nome do erro (NotAllowedError, InvalidStateError...) volta para o C#: a mensagem varia por navegador
const chamar = async (acao) => {
    try {
        return await acao();
    } catch (e) {
        throw new Error(e?.name || "Error");
    }
};

const descritores = (lista) => (lista ?? []).map((c) => ({ ...c, id: paraBytes(c.id) }));

/** Verdadeiro se o navegador conhece passkeys (WebAuthn). */
export function disponivel() {
    return typeof window.PublicKeyCredential === "function";
}

// campos nulos fazem alguns navegadores recusarem as opções
const semNulos = (valor) => JSON.parse(valor, (_, v) => (v === null ? undefined : v));

/** Cria uma passkey. Recebe as opções do servidor (JSON) e devolve a resposta do autenticador (JSON). */
export async function criar(opcoesJson) {
    const o = semNulos(opcoesJson);
    const publicKey = {
        ...o,
        challenge: paraBytes(o.challenge),
        user: { ...o.user, id: paraBytes(o.user.id) },
        excludeCredentials: descritores(o.excludeCredentials),
    };
    const credencial = await chamar(() => navigator.credentials.create({ publicKey }));
    const r = credencial.response;
    return JSON.stringify({
        id: credencial.id,
        rawId: paraTexto(credencial.rawId),
        type: credencial.type,
        response: {
            attestationObject: paraTexto(r.attestationObject),
            clientDataJSON: paraTexto(r.clientDataJSON),
            transports: typeof r.getTransports === "function" ? r.getTransports() : [],
        },
        clientExtensionResults: credencial.getClientExtensionResults?.() ?? {},
    });
}

/** Usa uma passkey (entrar ou confirmar a identidade). Devolve a assinatura do autenticador (JSON). */
export async function obter(opcoesJson) {
    const o = semNulos(opcoesJson);
    const publicKey = {
        ...o,
        challenge: paraBytes(o.challenge),
        allowCredentials: descritores(o.allowCredentials),
    };
    const credencial = await chamar(() => navigator.credentials.get({ publicKey }));
    const r = credencial.response;
    return JSON.stringify({
        id: credencial.id,
        rawId: paraTexto(credencial.rawId),
        type: credencial.type,
        response: {
            authenticatorData: paraTexto(r.authenticatorData),
            clientDataJSON: paraTexto(r.clientDataJSON),
            signature: paraTexto(r.signature),
            userHandle: paraTexto(r.userHandle),
        },
        clientExtensionResults: credencial.getClientExtensionResults?.() ?? {},
    });
}
