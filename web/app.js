const transactions = [
  { icon: "N", name: "Netflix", date: "Today · Entertainment", amount: "-$18.99", type: "negative", tone: "#ef5b67" },
  { icon: "↑", name: "Salary deposit", date: "1 Dec · Income", amount: "+$4,800.00", type: "positive", tone: "#55c5a3" },
  { icon: "C", name: "Corner Coffee", date: "30 Nov · Food", amount: "-$12.40", type: "negative", tone: "#9b7d65" },
  { icon: "↗", name: "Card payment", date: "29 Nov · Shopping", amount: "-$246.80", type: "negative", tone: "#816dff" },
];

const transactionList = document.querySelector("#transactionList");

transactionList.innerHTML = transactions.map((item) => `
  <div class="transaction">
    <div class="transaction-icon" style="color:${item.tone}; font-weight:800">${item.icon}</div>
    <div class="transaction-info">
      <strong>${item.name}</strong>
      <small>${item.date}</small>
    </div>
    <div class="transaction-amount ${item.type}">${item.amount}</div>
  </div>
`).join("");

const navItems = document.querySelectorAll(".nav-item");
const pageTitle = document.querySelector("#pageTitle");

navItems.forEach((item) => {
  item.addEventListener("click", () => {
    navItems.forEach((navItem) => navItem.classList.remove("active"));
    item.classList.add("active");
    const label = item.textContent.trim();
    pageTitle.textContent = label === "Overview" ? "Good morning, Dara" : label;
  });
});

const modalBackdrop = document.querySelector("#modalBackdrop");
const transferButton = document.querySelector("#transferButton");
const closeModal = document.querySelector("#closeModal");
const transferForm = document.querySelector("#transferForm");

function setModal(open) {
  modalBackdrop.hidden = !open;
  if (open) modalBackdrop.querySelector("input").focus();
}

transferButton.addEventListener("click", () => setModal(true));
closeModal.addEventListener("click", () => setModal(false));
modalBackdrop.addEventListener("click", (event) => {
  if (event.target === modalBackdrop) setModal(false);
});

transferForm.addEventListener("submit", (event) => {
  event.preventDefault();
  const data = new FormData(transferForm);
  alert(`Transfer of $${data.get("amount")} to ${data.get("recipient")} is ready for review.`);
  transferForm.reset();
  setModal(false);
});
