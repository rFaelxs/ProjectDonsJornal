/**
 * Passo 2 do onboarding: mostra quantas categorias estão marcadas e só habilita "Continuar"
 * com exatamente o número exigido (RN07). O servidor valida de novo; isto é só conforto.
 */
function contarCategorias() {
    const contador = document.getElementById('contador-categorias');
    if (!contador) return;

    const exigidas = Number(contador.dataset.exigidas);
    const caixas = Array.from(document.querySelectorAll('.caixa-categoria'));
    const avancar = document.getElementById('botao-avancar');

    function atualizar() {
        const marcadas = caixas.filter(c => c.checked).length;
        contador.textContent = `${marcadas} de ${exigidas} marcadas.`;
        avancar.disabled = marcadas !== exigidas;
    }

    caixas.forEach(c => c.addEventListener('change', atualizar));
    atualizar();
}

/**
 * Ao enviar, trava os botões e mostra que está processando. O passo do texto livre chama o
 * LLM local e pode levar minutos em CPU; sem isso a tela parece parada e o usuário clica de
 * novo. O botão desabilitado não é enviado, então a ação escolhida vai num campo oculto.
 */
function sinalizarEnvio() {
    const form = document.getElementById('form-onboarding');
    if (!form) return;

    form.addEventListener('submit', evento => {
        const botao = evento.submitter;
        if (botao?.name) {
            const acao = document.createElement('input');
            acao.type = 'hidden';
            acao.name = botao.name;
            acao.value = botao.value;
            form.appendChild(acao);
        }

        form.querySelectorAll('button').forEach(b => b.disabled = true);
        if (botao) botao.textContent = form.dataset.mensagemEspera || 'Aguarde…';
    });
}

contarCategorias();
sinalizarEnvio();
