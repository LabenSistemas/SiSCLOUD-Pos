const app = document.querySelector("#app");
const session = {
    token: sessionStorage.getItem("token") || "",
    name: sessionStorage.getItem("name") || ""
};
let keptQuery = "";
let keptFamily = null;

function el(tag, className, text) {
    const node = document.createElement(tag);
    if (className)
        node.className = className;
    if (text != null)
        node.textContent = text;
    return node;
}

async function api(path, options = {}) {
    const headers = { "Content-Type": "application/json" };
    if (session.token)
        headers.Authorization = "Bearer " + session.token;
    const response = await fetch(path, { ...options, headers });
    const data = await response.json().catch(() => ({}));
    if (response.status === 401) {
        logout(false);
        throw new Error(data.error || "Volvé a entrar.");
    }
    if (!response.ok)
        throw new Error(data.error || "No se pudo completar.");
    return data;
}

function logout(server) {
    if (server && session.token)
        api("/api/logout", { method: "POST" }).catch(() => {});
    session.token = "";
    session.name = "";
    sessionStorage.removeItem("token");
    sessionStorage.removeItem("name");
    renderLogin();
}

function banner(text) {
    return text ? el("p", "banner", text) : null;
}

function renderLogin(error) {
    app.replaceChildren();
    const screen = el("section", "screen pad login");
    screen.append(
        el("p", "brand", "SISCLOUD"),
        el("h1", null, "Comanda"),
        el("p", "hint", "Entrá con el mismo usuario de la caja.")
    );
    const notice = banner(error);
    if (notice)
        screen.append(notice);

    const user = document.createElement("input");
    user.type = "text";
    user.autocomplete = "username";
    user.autocapitalize = "none";
    const pass = document.createElement("input");
    pass.type = "password";
    pass.autocomplete = "current-password";
    const userField = el("label", "field");
    userField.append(el("span", null, "Usuario"), user);
    const passField = el("label", "field");
    passField.append(el("span", null, "Clave"), pass);

    const enter = el("button", "primary", "Entrar");
    enter.type = "button";
    enter.addEventListener("click", async () => {
        enter.disabled = true;
        try {
            const data = await api("/api/login", {
                method: "POST",
                body: JSON.stringify({ username: user.value, password: pass.value })
            });
            if (!data.tables) {
                renderLogin("Las mesas están desactivadas en la configuración.");
                return;
            }
            session.token = data.token;
            session.name = data.name;
            sessionStorage.setItem("token", data.token);
            sessionStorage.setItem("name", data.name);
            await renderTables();
        } catch (ex) {
            renderLogin(ex.message);
        }
    });
    pass.addEventListener("keydown", event => {
        if (event.key === "Enter")
            enter.click();
    });

    screen.append(userField, passField, enter);
    app.append(screen);
    user.focus();
}

async function renderTables(error) {
    app.replaceChildren();
    const screen = el("section", "screen");
    const bar = el("header", "bar");
    const title = el("h1", null, session.name || "Mesas");
    const exit = el("button", null, "Salir");
    exit.type = "button";
    exit.addEventListener("click", () => logout(true));
    bar.append(title, exit);
    const body = el("div", "pad");
    const notice = banner(error);
    if (notice)
        body.append(notice);
    body.append(el("p", "hint", "Elegí una mesa."));
    screen.append(bar, body);
    app.append(screen);

    try {
        const zones = await api("/api/tables");
        const list = el("div", "zones");
        if (zones.length === 0)
            list.append(el("p", "hint", "No hay mesas cargadas."));
        for (const zone of zones) {
            const block = el("section");
            block.append(el("h2", null, zone.name));
            const grid = el("div", "tables");
            for (const table of zone.tables) {
                const card = el("button", "table");
                card.type = "button";
                const state = el("span", "pill " + table.tone, table.state);
                card.append(el("strong", null, table.name));
                if (table.openedBy)
                    card.append(el("small", null, table.openedBy));
                card.append(state);
                if (table.totalText)
                    card.append(el("small", null, table.totalText));
                card.addEventListener("click", () => openTable(table.id));
                grid.append(card);
            }
            block.append(grid);
            list.append(block);
        }
        body.append(list);
    } catch (ex) {
        body.append(banner(ex.message));
    }
}

async function openTable(id) {
    keptQuery = "";
    keptFamily = null;
    try {
        const sale = await api("/api/tables/" + id + "/open", { method: "POST" });
        await renderOrder(sale);
    } catch (ex) {
        await renderTables(ex.message);
    }
}

async function renderOrder(sale, error) {
    app.replaceChildren();
    const screen = el("section", "screen");
    const bar = el("header", "bar");
    const back = el("button", null, "Mesas");
    back.type = "button";
    back.addEventListener("click", () => renderTables());
    const heading = el("div", "title");
    heading.append(el("h1", null, sale.table));
    if (sale.openedBy)
        heading.append(el("p", "who", sale.openedBy));
    bar.append(back, heading);
    const body = el("div", "pad");
    const notice = banner(error);
    if (notice)
        body.append(notice);

    const lines = el("div", "lines");
    if (sale.lines.length === 0)
        lines.append(el("p", "hint", "Todavía no hay productos."));
    for (const line of sale.lines) {
        const row = el("article", "line");
        const info = el("div");
        info.append(el("b", null, line.name));
        if (line.sent)
            info.append(el("span", "sent", "En cocina"));
        else if (line.note)
            info.append(el("span", "muted", line.note));
        const amount = el("div");
        amount.append(el("b", null, line.totalText), el("div", "muted", line.qty));
        row.append(info, amount);
        if (!line.sent) {
            const minus = el("button", "qty", "−");
            minus.type = "button";
            minus.addEventListener("click", () => changeQty(sale, line, Number(line.quantity) - 1));
            row.prepend(minus);
        } else {
            row.prepend(el("span"));
        }
        lines.append(row);
    }

    const search = document.createElement("input");
    search.type = "search";
    search.placeholder = "Buscar producto";
    search.enterKeyHint = "search";
    search.value = keptQuery;
    const chips = el("div", "chips");
    const products = el("div", "products");
    let familyId = keptFamily;
    let timer = 0;

    async function loadProducts() {
        const params = new URLSearchParams({ priceList: String(sale.priceList || 1) });
        if (familyId)
            params.set("familyId", String(familyId));
        if (search.value.trim())
            params.set("q", search.value.trim());
        products.replaceChildren(el("p", "hint", "Buscando…"));
        try {
            const rows = await api("/api/products?" + params.toString());
            products.replaceChildren();
            if (rows.length === 0)
                products.append(el("p", "hint", "No hay productos."));
            for (const row of rows) {
                const button = el("button", "product");
                button.type = "button";
                const swatch = el("i", "swatch");
                swatch.style.background = row.color || "#1F6F8B";
                const text = el("span");
                text.append(el("strong", null, row.name), el("small", "muted", row.code));
                button.append(swatch, text, el("em", null, row.priceText));
                button.addEventListener("click", () => addProduct(sale, row.id));
                products.append(button);
            }
        } catch (ex) {
            products.replaceChildren(banner(ex.message));
        }
    }

    function selectFamily(id, button) {
        familyId = id;
        keptFamily = id;
        for (const chip of chips.querySelectorAll(".chip"))
            chip.classList.toggle("on", chip === button);
        loadProducts();
    }

    const all = el("button", "chip", "Todas");
    all.type = "button";
    all.classList.toggle("on", familyId == null);
    all.addEventListener("click", () => selectFamily(null, all));
    chips.append(all);
    try {
        const families = await api("/api/families");
        for (const family of families) {
            const chip = el("button", "chip", family.name);
            chip.type = "button";
            chip.classList.toggle("on", family.id === familyId);
            chip.addEventListener("click", () => selectFamily(family.id, chip));
            chips.append(chip);
        }
    } catch (ex) {
        body.append(banner(ex.message));
    }

    search.addEventListener("input", () => {
        keptQuery = search.value;
        clearTimeout(timer);
        timer = setTimeout(loadProducts, 180);
    });

    const footer = el("div", "footer");
    const send = el("button", "primary", sale.pending > 0 ? "Enviar comanda (" + sale.pending + ")" : "Enviar comanda");
    send.type = "button";
    send.disabled = sale.pending === 0;
    send.addEventListener("click", () => sendComanda(sale));
    footer.append(send);

    body.append(lines, search, chips, products);
    screen.append(bar, body);
    app.replaceChildren(screen, footer);
    loadProducts();
}

async function addProduct(sale, productId) {
    try {
        const updated = await api("/api/sales/" + sale.id + "/lines", {
            method: "POST",
            body: JSON.stringify({ productId, quantity: 1 })
        });
        await renderOrder(updated);
    } catch (ex) {
        await renderOrder(sale, ex.message);
    }
}

async function changeQty(sale, line, quantity) {
    try {
        const updated = await api("/api/sales/" + sale.id + "/lines/" + line.id + "/quantity", {
            method: "POST",
            body: JSON.stringify({ quantity })
        });
        await renderOrder(updated);
    } catch (ex) {
        await renderOrder(sale, ex.message);
    }
}

async function sendComanda(sale) {
    try {
        const result = await api("/api/sales/" + sale.id + "/comanda", { method: "POST" });
        renderTicket(result.text);
    } catch (ex) {
        await renderOrder(sale, ex.message);
    }
}

function renderTicket(text) {
    app.replaceChildren();
    const screen = el("section", "screen");
    const bar = el("header", "bar");
    bar.append(el("h1", null, "Comanda enviada"));
    const body = el("div", "pad");
    body.append(el("pre", "ticket", text), el("p", "hint", "La mesa quedó registrada en la caja."));
    const back = el("button", "primary", "Volver a las mesas");
    back.type = "button";
    back.addEventListener("click", () => renderTables());
    body.append(back);
    screen.append(bar, body);
    app.append(screen);
}

if (session.token)
    renderTables().catch(() => renderLogin());
else
    renderLogin();
