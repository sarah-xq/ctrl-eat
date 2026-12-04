(() => {
    const list = document.querySelector("[data-recipe-ingredient-list]");
    const template = document.getElementById("recipe-ingredient-template");
    const addButton = document.querySelector("[data-add-recipe-ingredient]");
    if (!list || !template || !addButton) return;

    const reindex = () => {
        list.querySelectorAll("[data-recipe-ingredient-row]").forEach((row, index) => {
            row.querySelectorAll("[data-recipe-field]").forEach(field => {
                const fieldName = field.dataset.recipeField;
                field.name = `Input.Ingredients[${index}].${fieldName}`;
                field.id = `recipe-ingredient-${index}-${fieldName}`;
            });
            row.querySelectorAll("label[for]").forEach(label => {
                const fieldName = label.htmlFor.substring(label.htmlFor.lastIndexOf("-") + 1);
                label.htmlFor = `recipe-ingredient-${index}-${fieldName}`;
            });
        });
    };

    addButton.addEventListener("click", () => {
        const index = list.querySelectorAll("[data-recipe-ingredient-row]").length;
        list.insertAdjacentHTML("beforeend", template.innerHTML.replaceAll("__index__", String(index)));
        reindex();
    });

    list.addEventListener("click", event => {
        if (!(event.target instanceof Element)) return;
        const removeButton = event.target.closest("[data-remove-recipe-ingredient]");
        if (!removeButton) return;
        removeButton.closest("[data-recipe-ingredient-row]")?.remove();
        reindex();
    });

    reindex();
})();