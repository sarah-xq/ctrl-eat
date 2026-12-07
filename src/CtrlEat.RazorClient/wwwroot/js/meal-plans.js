(function () {
    const list = document.querySelector('[data-snack-list]');
    const addButton = document.querySelector('[data-add-snack]');
    const template = document.getElementById('snack-template');
    if (!list || !addButton || !template) return;

    function setItemType(row, clearPrevious) {
        const recipeToggle = row.querySelector('[data-snack-field="isRecipe"]');
        const nextType = recipeToggle.checked ? 'recipe' : 'ingredient';
        const previousType = row.dataset.snackType;
        if (clearPrevious && previousType !== nextType) {
            const previousSelection = row.querySelector(`[data-snack-kind="${previousType}"]`);
            if (previousSelection) previousSelection.value = '';
        }

        row.dataset.snackType = nextType;
        row.querySelectorAll('[data-snack-kind]').forEach((selection) => {
            const active = selection.dataset.snackKind === nextType;
            selection.disabled = !active;
            selection.closest('[data-snack-selection]').hidden = !active;
        });
    }

    function renumber() {
        list.querySelectorAll('[data-snack-row]').forEach((row, index) => {
            row.querySelectorAll('[data-snack-field]').forEach((field) => {
                const suffix = field.dataset.snackField;
                const property = suffix === 'isRecipe' ? 'IsRecipe' : suffix === 'itemId' ? 'ItemId' : suffix === 'quantity' ? 'Quantity' : 'Unit';
                field.name = `Input.Snacks[${index}].${property}`;
                field.id = suffix === 'itemId'
                    ? `snack-${field.dataset.snackKind}-${index}`
                    : field.name.replaceAll('.', '_').replaceAll('[', '_').replaceAll(']', '_');
            });
            row.querySelectorAll('input[type="hidden"]').forEach((field) => {
                if (field.dataset.snackHidden === 'isRecipe' || field.name.endsWith('.IsRecipe')) {
                    field.name = `Input.Snacks[${index}].IsRecipe`;
                }
            });
        });
    }

    function addRow() {
        const index = list.querySelectorAll('[data-snack-row]').length;
        list.insertAdjacentHTML('beforeend', template.innerHTML.replaceAll('__index__', String(index)));
        const row = list.lastElementChild;
        setItemType(row, false);
        renumber();
    }

    list.addEventListener('click', (event) => {
        if (!(event.target instanceof Element)) return;
        const removeButton = event.target.closest('[data-remove-snack]');
        if (removeButton) {
            removeButton.closest('[data-snack-row]').remove();
            renumber();
        }
    });
    list.addEventListener('change', (event) => {
        if (!(event.target instanceof Element)) return;
        const recipeToggle = event.target.closest('[data-snack-field="isRecipe"]');
        if (recipeToggle) setItemType(recipeToggle.closest('[data-snack-row]'), true);
    });
    addButton.addEventListener('click', addRow);
    list.querySelectorAll('[data-snack-row]').forEach((row) => setItemType(row, false));
    renumber();
})();