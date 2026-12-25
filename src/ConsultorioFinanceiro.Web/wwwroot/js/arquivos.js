// Entrega ao navegador um arquivo que já está na memória. O endereço temporário é desfeito em seguida.
export function salvar(nome, tipo, bytes) {
    const endereco = URL.createObjectURL(new Blob([bytes], { type: tipo }));
    const link = document.createElement("a");
    link.href = endereco;
    link.download = nome;
    document.body.append(link);
    link.click();
    link.remove();
    setTimeout(() => URL.revokeObjectURL(endereco), 60_000);
}
